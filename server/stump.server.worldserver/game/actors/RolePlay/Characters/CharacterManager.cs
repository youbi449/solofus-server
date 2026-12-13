using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using NLog;
using Stump.Core.IO;
using Stump.DofusProtocol.Enums;
using Stump.Server.BaseServer.Database;
using Stump.Server.BaseServer.IPC.Messages;
using Stump.Server.WorldServer.Core.IPC;
using Stump.Server.WorldServer.Core.Network;
using Stump.Server.WorldServer.Database.Characters;
using Stump.Server.WorldServer.Database.Shortcuts;
using Stump.Server.WorldServer.Game.Breeds;
using Stump.Server.WorldServer.Game.Spells;

namespace Stump.Server.WorldServer.Game.Actors.RolePlay.Characters
{
    public class CharacterManager : DataManager<CharacterManager>
    {
        private static readonly Logger logger = LogManager.GetCurrentClassLogger();

        /// <summary>
        /// Called before the record is saved
        /// </summary>
        public event Action<CharacterRecord> CreatingCharacter;

        private void OnCreatingCharacter(CharacterRecord record)
        {
            var handler = CreatingCharacter;
            if (handler != null) handler(record);
        }

        /// <summary>
        ///   Maximum number of characters you can create/store in your account
        /// </summary>
        // Game rule: hardcoded on purpose, not configurable.
        public static uint MaxCharacterSlot = 5;

        private static readonly Regex m_nameCheckerRegex = new Regex(
            "^[A-Z][a-z]{2,9}(?:-[A-Za-z][a-z]{2,9}|[a-z]{1,10})$", RegexOptions.Compiled);

        public CharacterRecord GetCharacterById(int id)
        {
            WorldServer.Instance.IOTaskPool.EnsureContext();
            return Database.Query<CharacterRecord>(string.Format(CharacterRelator.FetchById, id)).FirstOrDefault();
        }

        public CharacterRecord GetCharacterByName(string name)
        {
            WorldServer.Instance.IOTaskPool.EnsureContext();
            return Database.Query<CharacterRecord>(CharacterRelator.FetchByName, name).FirstOrDefault();
        }

        public List<CharacterRecord> GetCharactersByAccount(WorldClient client)
        {
            return GetCharactersByAccount(client.Account);
        }

        public List<CharacterRecord> GetCharactersByAccount(Stump.Server.BaseServer.IPC.Objects.AccountData account)
        {
            WorldServer.Instance.IOTaskPool.EnsureContext();

            if (account.Characters == null ||
                account.Characters.Count == 0)
                return new List<CharacterRecord>();

            var characterIds =
                account.Characters.Where(x => x.WorldId == WorldServer.ServerInformation.Id)
                      .Select(x => x.CharacterId).ToList();

            if (characterIds.Count == 0)
                return new List<CharacterRecord>();

            var characters = Database.Fetch<CharacterRecord>(string.Format(CharacterRelator.FetchByMultipleId, characterIds.ToCSV(",")));

            return characters;
        }

        public bool DoesNameExist(string name)
        {
            WorldServer.Instance.IOTaskPool.EnsureContext();
            return Database.ExecuteScalar<object>("SELECT 1 FROM characters WHERE Name=@0 AND DeletedDate IS NULL", name) != null;
        }

        public void CreateCharacter(WorldClient client, string name, sbyte breedId, bool sex,
                                                           IEnumerable<int> colors, int headId, Action successCallback, Action<CharacterCreationResultEnum> failCallback)
        {
            WorldServer.Instance.IOTaskPool.EnsureContext();

            if (client.Characters.Count(x => !x.IsDeleted) >= MaxCharacterSlot && client.UserGroup.Role <= RoleEnum.Player)
            {
                failCallback(CharacterCreationResultEnum.ERR_TOO_MANY_CHARACTERS);
                return;
            }

            if (DoesNameExist(name))
            {
                failCallback(CharacterCreationResultEnum.ERR_NAME_ALREADY_EXISTS);
                return;
            }

            if (!client.UserGroup.IsGameMaster && !m_nameCheckerRegex.IsMatch(name))
            {
                failCallback(CharacterCreationResultEnum.ERR_INVALID_NAME);
                return;
            }

            var breed = BreedManager.Instance.GetBreed(breedId);

            if (breed == null ||
                !client.Account.CanUseBreed(breedId) || !BreedManager.Instance.IsBreedAvailable(breedId))
            {
                failCallback(CharacterCreationResultEnum.ERR_NOT_ALLOWED);
                return;
            }

            var head = BreedManager.Instance.GetHead(headId);

            if (head == null || head.Breed != breedId || head.Gender == 1 != sex)
            {
                failCallback(CharacterCreationResultEnum.ERR_NO_REASON);
                return;
            }

            var look = breed.GetLook(sex ? SexTypeEnum.SEX_FEMALE : SexTypeEnum.SEX_MALE, true);
            var i = 0;
            var breedColors = !sex ? breed.MaleColors : breed.FemaleColors;
            foreach (var color in colors)
            {
                if (breedColors.Length > i)
                {
                    look.AddColor(i + 1, color == -1 ? Color.FromArgb((int)breedColors[i]) : Color.FromArgb(color));
                }

                i++;
            }

            foreach (var skin in head.Skins)
                look.AddSkin(skin);

            CharacterRecord record;
            using (var transaction = Database.GetTransaction())
            {
                record = new CharacterRecord(breed)
                {
                    Experience = ExperienceManager.Instance.GetCharacterLevelExperience((ushort)breed.StartLevel),
                    Name = name,
                    Sex = sex ? SexTypeEnum.SEX_FEMALE : SexTypeEnum.SEX_MALE,
                    Head = headId,
                    DefaultLook = look,
                    LastLook = look,
                    CreationDate = DateTime.Now,
                    LastUsage = DateTime.Now,
                    AlignmentSide = AlignmentSideEnum.ALIGNMENT_NEUTRAL,
                    WarnOnConnection = true,
                    WarnOnLevel = true,
                    PlayerLifeStatus = PlayerLifeStatusEnum.STATUS_ALIVE_AND_KICKING,
                    Energy = 10000,
                    EnergyMax = 10000,
                    RankId = 1,
                    RankExp = 0,
                    HavenBagsCSV = "1;2",
                    AccountId = client.Account.Id
                };

                Database.Insert(record);

                // add items here

                var spellsToLearn = from spell in breed.Spells
                                    where spell.ObtainLevel <= breed.StartLevel
                                    orderby spell.ObtainLevel, spell.Spell ascending
                                    select spell;

                var slot = 0;
                foreach (var spellRecord in spellsToLearn.Select(learnableSpell => SpellManager.Instance.CreateSpellRecord(record,
                    SpellManager.Instance.
                        GetSpellTemplate(
                            learnableSpell.
                                Spell), 63)))
                {
                    Database.Insert(spellRecord);

                    var shortcut = new SpellShortcut(record, slot, (short)spellRecord.SpellId);
                    Database.Insert(shortcut);
                    slot++;
                }

                foreach (var itemRecord in breed.Items.Select(startItem => startItem.GenerateItemRecord(record)))
                {
                    Database.Insert(itemRecord);
                }

                OnCreatingCharacter(record);

                if (client.Characters == null)
                    client.Characters = new List<CharacterRecord>();

                client.Characters.Insert(0, record);
                transaction.Complete();
            }

            IPCAccessor.Instance.SendRequest(new AddCharacterMessage(client.Account.Id, record.Id),
                                             x => successCallback(),
                                             x =>
                                             {
                                                 // todo cascade
                                                 Database.Delete(record);
                                                 failCallback(CharacterCreationResultEnum.ERR_NO_REASON);
                                             });
            ;

            logger.Debug("Character {0} created", record.Name);
        }

        #region Character Name Random Generation

        // Instance partagée pour éviter le problème de seed identique quand
        // new Random() est appelé plusieurs fois dans la même milliseconde.
        private static readonly Random s_nameRandom = new Random();
        private static readonly object s_nameRandomLock = new object();

        private static readonly string[] s_syllables = {
            "ka", "lo", "rin", "eth", "dra", "mor", "za", "el", "tor", "sha",
            "bel", "an", "or", "tha", "ul", "ven", "is", "na", "mi", "li",
            "ke", "ra", "do", "fa", "ga", "ha", "ya", "ze", "xi", "qu",
            "bal", "dor", "mir", "thel", "vor", "zan", "ari", "ion", "sel", "tri",
            "um", "ir", "ur", "oth", "arn", "esh", "val", "nor", "kil", "tyr"
        };

        public string GenerateName()
        {
            int parts;
            string[] picked;

            lock (s_nameRandomLock)
            {
                parts = s_nameRandom.Next(2, 5); // entre 2 et 4 syllabes
                picked = new string[parts];
                for (int i = 0; i < parts; i++)
                    picked[i] = s_syllables[s_nameRandom.Next(s_syllables.Length)];
            }

            string name = string.Concat(picked);
            return char.ToUpper(name[0]) + name.Substring(1);
        }

        #endregion
    }
}
