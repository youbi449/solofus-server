using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Stump.Core.Reflection;
using Stump.DofusProtocol.Enums;
using Stump.DofusProtocol.Messages;
using Stump.DofusProtocol.Types;
using Stump.Server.WorldServer.Core.Network;
using Stump.Server.WorldServer.Database.Characters;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;

namespace Stump.Server.WorldServer.Game.Characters.Builds
{
    /// <summary>Builds 2.73 : memorise caracteristiques, equipement et raccourcis de sorts, puis les reapplique (PresetUseRequest).</summary>
    public class CharacterBuildManager : Singleton<CharacterBuildManager>
    {
        public const int MaxBuilds = 60;
        public const int MaxNameLength = 32;

        // Codes du Flash : PresetSaveResultEnum / PresetUseResultEnum / PresetDeleteResultEnum.
        public const sbyte SaveErrUnknown = 2, SaveErrTooMany = 3, SaveErrInvalidState = 4, SaveErrInvalidId = 6;
        public const sbyte UseOk = 1, UseOkPartial = 2, UseErrBadId = 5, UseErrInvalidState = 6, UseErrStats = 7;
        public const sbyte DeleteOk = 1, DeleteErrBadId = 3;

        private static readonly string[] StatKeywords = { "strength", "vitality", "wisdom", "chance", "agility", "intelligence" };

        private static StatsBoostTypeEnum BoostTypeOf(string keyword)
        {
            switch (keyword)
            {
                case "strength": return StatsBoostTypeEnum.Strength;
                case "vitality": return StatsBoostTypeEnum.Vitality;
                case "wisdom": return StatsBoostTypeEnum.Wisdom;
                case "chance": return StatsBoostTypeEnum.Chance;
                case "agility": return StatsBoostTypeEnum.Agility;
                default: return StatsBoostTypeEnum.Intelligence;
            }
        }

        private static PlayerFields FieldOf(string keyword)
        {
            switch (keyword)
            {
                case "strength": return PlayerFields.Strength;
                case "vitality": return PlayerFields.Vitality;
                case "wisdom": return PlayerFields.Wisdom;
                case "chance": return PlayerFields.Chance;
                case "agility": return PlayerFields.Agility;
                default: return PlayerFields.Intelligence;
            }
        }

        public List<CharacterBuildRecord> GetBuilds(Character character)
            => WorldServer.Instance.DBAccessor.Database.Fetch<CharacterBuildRecord>(CharacterBuildRelator.FetchByOwner, character.Id);

        // ---- Serialisation du contenu ---------------------------------------------------------------------

        private static string SerializeStats(Character character)
            => string.Join(",", StatKeywords.Select(k =>
            {
                var field = character.Stats[FieldOf(k)];
                return k + ":" + field.Base + ":" + field.Additional;
            }).ToArray());

        private static string SerializeItems(Character character)
            => string.Join(",", character.Inventory.GetEquipedItems()
                .Select(i => (int)i.Position + ":" + i.Template.Id + ":" + i.Guid).ToArray());

        private static string SerializeSpells(Character character)
            => string.Join(";", character.Shortcuts.SpellsShortcuts.Values
                .GroupBy(s => s.SpellId)
                .Select(g => g.Key + ":" + string.Join("|", g.Select(s => s.Slot.ToString(CultureInfo.InvariantCulture)).ToArray())).ToArray());

        private static IEnumerable<string[]> Rows(string text, char separator)
            => (text ?? "").Split(new[] { separator }, StringSplitOptions.RemoveEmptyEntries).Select(r => r.Split(':'));

        private static int ToInt(string s)
        {
            int v;
            return int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : 0;
        }

        // ---- Reseau --------------------------------------------------------------------------------------

        public IconNamedPreset ToNetwork(CharacterBuildRecord build, Character character)
        {
            var stats = Rows(build.Stats, ',').Where(r => r.Length >= 3)
                .Select(r => new CharacterCharacteristicForPreset(r[0], (short)ToInt(r[1]), (short)ToInt(r[2]), 0)).ToArray();
            var items = Rows(build.Items, ',').Where(r => r.Length >= 3)
                .Select(r => new ItemForPreset((short)ToInt(r[0]), (uint)ToInt(r[1]), (uint)ToInt(r[2]))).ToArray();
            var spells = Rows(build.Spells, ';').Where(r => r.Length >= 2)
                .Select(r => new SpellForPreset((ushort)ToInt(r[0]), r[1].Split('|').Select(s => (short)ToInt(s)).ToArray())).ToArray();

            return new IconNamedPreset(build.IconId, build.Name ?? "")
            {
                ObjectId = build.PresetId,
                Presets = new Preset[]
                {
                    new FullStatsPreset(build.PresetId, stats),
                    new ItemsPreset(build.PresetId, items, build.MountEquipped, character.Look.GetEntityLook()),
                    new SpellsPreset(build.PresetId, spells),
                },
            };
        }

        public void SendAll(WorldClient client)
        {
            var character = client.Character;
            var builds = GetBuilds(character);
            if (builds.Count == 0)
                return;

            client.Send(new PresetsMessage(builds.Select(b => (Preset)ToNetwork(b, character)).ToArray()));
        }

        // ---- Sauvegarde ----------------------------------------------------------------------------------

        public void Save(WorldClient client, IconNamedPresetSaveRequestMessage message)
        {
            var character = client.Character;
            var name = (message.Name ?? "").Trim();
            if (name.Length < 1 || name.Length > MaxNameLength)
            {
                client.Send(new PresetSaveErrorMessage(message.PresetId, SaveErrUnknown));
                return;
            }

            if (character.IsInFight())
            {
                client.Send(new PresetSaveErrorMessage(message.PresetId, SaveErrInvalidState));
                return;
            }

            var builds = GetBuilds(character);
            var build = message.PresetId >= 0 ? builds.FirstOrDefault(b => b.PresetId == message.PresetId) : null;
            var isNew = build == null;

            if (isNew)
            {
                if (message.PresetId >= 0)
                {
                    client.Send(new PresetSaveErrorMessage(message.PresetId, SaveErrInvalidId));
                    return;
                }

                if (builds.Count >= MaxBuilds)
                {
                    client.Send(new PresetSaveErrorMessage(message.PresetId, SaveErrTooMany));
                    return;
                }

                build = new CharacterBuildRecord
                {
                    CharacterId = character.Id,
                    PresetId = (short)(builds.Count == 0 ? 1 : builds.Max(b => b.PresetId) + 1),
                };
            }

            build.Name = name;
            build.IconId = message.SymbolId;

            // Un build neuf memorise toujours l'etat courant ; un build existant ne le remplace que si le client le demande.
            if (isNew || message.UpdateData)
            {
                build.Stats = SerializeStats(character);
                build.Items = SerializeItems(character);
                build.MountEquipped = character.HasEquippedMount();
                build.Spells = SerializeSpells(character);
            }

            var database = WorldServer.Instance.DBAccessor.Database;
            if (isNew)
                database.Insert(build);
            else
                database.Update(build);

            client.Send(new PresetSavedMessage(build.PresetId, ToNetwork(build, character)));
        }

        // ---- Suppression ---------------------------------------------------------------------------------

        public void Delete(WorldClient client, short presetId)
        {
            var build = GetBuilds(client.Character).FirstOrDefault(b => b.PresetId == presetId);
            if (build == null)
            {
                client.Send(new PresetDeleteResultMessage(presetId, DeleteErrBadId));
                return;
            }

            WorldServer.Instance.DBAccessor.Database.Delete(build);
            client.Send(new PresetDeleteResultMessage(presetId, DeleteOk));
        }

        // ---- Application ---------------------------------------------------------------------------------

        /// <summary>Points de caracteristiques necessaires pour atteindre target depuis zero (paliers de la classe).</summary>
        private static int CostToReach(Character character, string keyword, int target)
        {
            var breed = character.Breed;
            var thresholds = breed.GetThresholds(BoostTypeOf(keyword));
            var actual = 0;
            var cost = 0;
            while (actual < target)
            {
                var step = thresholds[breed.GetThresholdIndex(actual, thresholds)];
                cost += (int)step[1];
                actual += step.Length > 2 ? (int)step[2] : 1;
            }

            return cost;
        }

        public void Use(WorldClient client, short presetId)
        {
            var character = client.Character;
            var build = GetBuilds(character).FirstOrDefault(b => b.PresetId == presetId);
            if (build == null)
            {
                client.Send(new PresetUseResultMessage(presetId, UseErrBadId));
                return;
            }

            if (character.IsInFight() || character.IsInIncarnation)
            {
                client.Send(new PresetUseResultMessage(presetId, UseErrInvalidState));
                return;
            }

            // Caracteristiques : on verifie que le build tient dans les points du personnage avant de toucher quoi que ce soit.
            var stats = Rows(build.Stats, ',').Where(r => r.Length >= 3).Select(r => new { Keyword = r[0], Base = ToInt(r[1]) }).ToList();
            var available = Math.Min(character.Level - 1, 199) * 5;
            var cost = stats.Sum(s => CostToReach(character, s.Keyword, s.Base));
            if (stats.Count > 0 && cost > available)
            {
                client.Send(new PresetUseResultMessage(presetId, UseErrStats));
                return;
            }

            foreach (var stat in stats)
                character.Stats[FieldOf(stat.Keyword)].Base = (short)stat.Base;
            if (stats.Count > 0)
            {
                character.StatsPoints = (ushort)Math.Max(0, available - cost);
                character.RefreshStats();
            }

            // Equipement : on desequipe ce qui n'est pas a sa place, puis on equipe ce que le build demande.
            var wanted = Rows(build.Items, ',').Where(r => r.Length >= 3)
                .Select(r => new { Position = (CharacterInventoryPositionEnum)ToInt(r[0]), Gid = ToInt(r[1]), Uid = ToInt(r[2]) }).ToList();
            var missing = new List<ushort>();

            foreach (var item in character.Inventory.GetEquipedItems())
            {
                if (item.Position == CharacterInventoryPositionEnum.ACCESSORY_POSITION_PETS)
                    continue;
                if (!wanted.Any(w => w.Position == item.Position && w.Gid == item.Template.Id))
                    character.Inventory.MoveItem(item, CharacterInventoryPositionEnum.INVENTORY_POSITION_NOT_EQUIPED);
            }

            foreach (var want in wanted)
            {
                var current = character.Inventory.TryGetItem(want.Position);
                if (current != null && current.Template.Id == want.Gid)
                    continue;

                var candidate = character.Inventory.TryGetItem(want.Uid);
                if (candidate == null || candidate.Template.Id != want.Gid || candidate.IsEquiped())
                    candidate = character.Inventory.GetItems(i => i.Template.Id == want.Gid && !i.IsEquiped()).FirstOrDefault();

                if (candidate == null)
                {
                    missing.Add((ushort)want.Gid);
                    continue;
                }

                character.Inventory.MoveItem(candidate, want.Position);
            }

            // Raccourcis de sorts.
            var spells = Rows(build.Spells, ';').Where(r => r.Length >= 2).ToList();
            if (spells.Count > 0)
            {
                foreach (var slot in character.Shortcuts.SpellsShortcuts.Keys.ToList())
                    character.Shortcuts.RemoveShortcut(ShortcutBarEnum.SPELL_SHORTCUT_BAR, slot);

                foreach (var row in spells)
                {
                    var spellId = (short)ToInt(row[0]);
                    if (!character.Spells.HasSpell(spellId))
                        continue;
                    foreach (var slot in row[1].Split('|'))
                        character.Shortcuts.AddSpellShortcut(ToInt(slot), spellId);
                }
            }

            if (missing.Count > 0)
                client.Send(new PresetUseResultWithMissingIdsMessage(presetId, UseOkPartial, missing.ToArray()));
            else
                client.Send(new PresetUseResultMessage(presetId, UseOk));
        }
    }
}
