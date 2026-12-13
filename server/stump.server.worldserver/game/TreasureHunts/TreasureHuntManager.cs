using System;
using System.Collections.Generic;
using System.Linq;
using Stump.Core.Reflection;
using Stump.DofusProtocol.Messages;
using Stump.DofusProtocol.Types;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Monsters;
using Stump.Server.WorldServer.Game.Fights;
using Stump.Server.WorldServer.Game.Items;
using Stump.Server.WorldServer.Game.Items.Player;
using Stump.Server.WorldServer.Game.Maps;
using Stump.Server.WorldServer.Game.Maps.Cells;
using Stump.Server.WorldServer.Handlers.Context;
using Stump.DofusProtocol.Enums;

namespace Stump.Server.WorldServer.Game.TreasureHunts
{
    /// <summary>Un indice de chasse : « aller N cartes vers X » (TreasureHuntStepFollowDirection), arrivee en coordonnees de carte.</summary>
    public class HuntStep
    {
        public sbyte Direction;
        public ushort Count;
        public int X;
        public int Y;
    }

    public class HuntCheckpoint
    {
        public int StartX;
        public int StartY;
        public int StartMapId;
        public List<HuntStep> Steps = new List<HuntStep>();
    }

    public class HuntFlag
    {
        public int MapId;
        public sbyte State; // 0 inconnu, 1 correct, 2 faux (TreasureHuntFlagStateEnum)
    }

    /// <summary>Donnees des chasses legendaires (LegendaryTreasureHunts.d2o 2.73).</summary>
    public class LegendaryHuntData
    {
        public ushort Id;
        public int Level;
        public int ChestId;
        public int MonsterId;
        public int MapItemId;
        public double XpRatio;
    }

    public class TreasureHunt
    {
        public Character Owner;
        public sbyte Type;
        public int LegendaryId;
        public List<HuntCheckpoint> Checkpoints = new List<HuntCheckpoint>();
        public int Current;
        public int Revealed = 1;
        public List<HuntFlag> Flags = new List<HuntFlag>();
        public int Retries;
        public bool FightRunning;
        public bool WrongKnown;

        public HuntCheckpoint Checkpoint => Checkpoints[Current];
    }

    /// <summary>
    /// Chasses au tresor 2.73 (classique et legendaire). Les indices sont des deplacements « N cartes vers X » valides sur la grille de la
    /// carte du monde ; le joueur pose un drapeau sur chaque carte d'arrivee, puis creuse sur la derniere. Le serveur officiel s'appuie sur
    /// des points d'interet par carte que les donnees locales ne contiennent pas : seuls les indices de direction sont generes.
    /// </summary>
    public class TreasureHuntManager : Singleton<TreasureHuntManager>
    {
        public const sbyte TypeClassic = 0;
        public const sbyte TypeLegendary = 2;

        public const int DigRetries = 4;
        public const int FlagOk = 1, FlagWrong = 2, FlagTooMany = 3, FlagImpossible = 4, FlagWrongIndex = 5, FlagSameMap = 6;
        public const int DigNewHint = 1, DigFinished = 2, DigWrong = 3, DigLost = 4, DigImpossible = 5, DigWrongAndKnown = 6;
        public const int RequestOk = 1, RequestNoQuest = 2, RequestAlready = 3, RequestNotAvailable = 4;

        static readonly Random m_random = new Random();
        static readonly sbyte[] m_directions = { 0, 2, 4, 6 }; // est, sud, ouest, nord (DirectionsEnum)

        public static readonly LegendaryHuntData[] LegendaryHunts =
        {
            new LegendaryHuntData { Id = 29, Level = 10, ChestId = 15905, MonsterId = 463, MapItemId = 15904, XpRatio = 10 },
            new LegendaryHuntData { Id = 8, Level = 30, ChestId = 15402, MonsterId = 460, MapItemId = 15378, XpRatio = 10 },
            new LegendaryHuntData { Id = 33, Level = 60, ChestId = 16047, MonsterId = 464, MapItemId = 16040, XpRatio = 10 },
            new LegendaryHuntData { Id = 53, Level = 80, ChestId = 20196, MonsterId = 3724, MapItemId = 20192, XpRatio = 1 },
            new LegendaryHuntData { Id = 57, Level = 100, ChestId = 23744, MonsterId = 6542, MapItemId = 23743, XpRatio = 10 },
            new LegendaryHuntData { Id = 34, Level = 130, ChestId = 16046, MonsterId = 3762, MapItemId = 16041, XpRatio = 10 },
            new LegendaryHuntData { Id = 20, Level = 130, ChestId = 15540, MonsterId = 3524, MapItemId = 15534, XpRatio = 10 },
            new LegendaryHuntData { Id = 14, Level = 130, ChestId = 15399, MonsterId = 404, MapItemId = 15391, XpRatio = 10 },
            new LegendaryHuntData { Id = 54, Level = 140, ChestId = 20197, MonsterId = 3724, MapItemId = 20193, XpRatio = 1 },
            new LegendaryHuntData { Id = 48, Level = 150, ChestId = 17256, MonsterId = 555, MapItemId = 17262, XpRatio = 10 },
            new LegendaryHuntData { Id = 47, Level = 160, ChestId = 17255, MonsterId = 4017, MapItemId = 17254, XpRatio = 10 },
            new LegendaryHuntData { Id = 46, Level = 180, ChestId = 17248, MonsterId = 4016, MapItemId = 17247, XpRatio = 10 },
            new LegendaryHuntData { Id = 55, Level = 180, ChestId = 20198, MonsterId = 3724, MapItemId = 20194, XpRatio = 1 },
            new LegendaryHuntData { Id = 15, Level = 180, ChestId = 15486, MonsterId = 2908, MapItemId = 15479, XpRatio = 10 },
            new LegendaryHuntData { Id = 51, Level = 186, ChestId = 17857, MonsterId = 4402, MapItemId = 17855, XpRatio = 1 },
            new LegendaryHuntData { Id = 5, Level = 200, ChestId = 15401, MonsterId = 3761, MapItemId = 15382, XpRatio = 10 },
            new LegendaryHuntData { Id = 35, Level = 200, ChestId = 16045, MonsterId = 3244, MapItemId = 16042, XpRatio = 10 },
            new LegendaryHuntData { Id = 50, Level = 200, ChestId = 17653, MonsterId = 4329, MapItemId = 17643, XpRatio = 10 },
            new LegendaryHuntData { Id = 45, Level = 200, ChestId = 17241, MonsterId = 3668, MapItemId = 17240, XpRatio = 10 },
            new LegendaryHuntData { Id = 56, Level = 200, ChestId = 20199, MonsterId = 3724, MapItemId = 20195, XpRatio = 1 },
        };

        readonly Dictionary<int, TreasureHunt> m_hunts = new Dictionary<int, TreasureHunt>();
        Dictionary<long, Map> m_outdoorMaps;

        // ---- carte du monde ---------------------------------------------------------------------------

        static long Key(int worldMap, int x, int y) => ((long)worldMap << 40) ^ ((long)(x + 20000) << 20) ^ (long)(y + 20000);

        Map FindOutdoorMap(int worldMap, int x, int y)
        {
            if (m_outdoorMaps == null)
            {
                var index = new Dictionary<long, Map>();
                foreach (var map in World.Instance.GetMaps().Where(m => m.Outdoor && m.Position != null))
                {
                    var key = Key(map.WorldMap, map.Position.X, map.Position.Y);
                    if (!index.ContainsKey(key))
                        index[key] = map;
                }

                m_outdoorMaps = index;
            }

            m_outdoorMaps.TryGetValue(Key(worldMap, x, y), out var found);
            return found;
        }

        static void Delta(sbyte direction, out int dx, out int dy)
        {
            dx = direction == 0 ? 1 : direction == 4 ? -1 : 0;
            dy = direction == 2 ? 1 : direction == 6 ? -1 : 0;
        }

        /// <summary>Genere les indices d'un palier : des deplacements en ligne droite entre cartes exterieures existantes, tous distincts.</summary>
        List<HuntStep> GenerateSteps(int worldMap, int startX, int startY, int count)
        {
            for (var attempt = 0; attempt < 60; attempt++)
            {
                var steps = new List<HuntStep>();
                var visited = new HashSet<long> { Key(worldMap, startX, startY) };
                int x = startX, y = startY;

                for (var i = 0; i < count; i++)
                {
                    HuntStep step = null;
                    for (var tries = 0; tries < 20 && step == null; tries++)
                    {
                        var direction = m_directions[m_random.Next(m_directions.Length)];
                        var length = m_random.Next(1, 5);
                        Delta(direction, out var dx, out var dy);

                        var ok = true;
                        for (var k = 1; k <= length && ok; k++)
                            ok = FindOutdoorMap(worldMap, x + dx * k, y + dy * k) != null;

                        if (ok && !visited.Contains(Key(worldMap, x + dx * length, y + dy * length)))
                            step = new HuntStep { Direction = direction, Count = (ushort)length, X = x + dx * length, Y = y + dy * length };
                    }

                    if (step == null)
                        break;

                    steps.Add(step);
                    visited.Add(Key(worldMap, step.X, step.Y));
                    x = step.X;
                    y = step.Y;
                }

                if (steps.Count == count)
                    return steps;
            }

            return null;
        }

        // ---- demarrage --------------------------------------------------------------------------------

        public TreasureHunt Get(Character character)
        {
            m_hunts.TryGetValue(character.Id, out var hunt);
            return hunt;
        }

        public int StartClassic(Character character)
        {
            if (Get(character) != null)
                return RequestAlready;

            var hunt = Build(character, TypeClassic, 0, character.Level < 60 ? 1 : character.Level < 120 ? 2 : 3, m_random.Next(3, 6));
            if (hunt == null)
                return RequestNoQuest;

            Begin(character, hunt);
            return RequestOk;
        }

        public int StartLegendary(Character character, ushort legendaryId)
        {
            var data = LegendaryHunts.FirstOrDefault(x => x.Id == legendaryId);
            if (data == null)
                return RequestNotAvailable;

            if (Get(character) != null)
                return RequestAlready;

            var mapItem = FindMapItem(character, data);
            if (mapItem == null)
                return RequestNotAvailable;

            var hunt = Build(character, TypeLegendary, legendaryId, 2, m_random.Next(4, 7));
            if (hunt == null)
                return RequestNoQuest;

            character.Inventory.RemoveItem(mapItem, 1);
            Begin(character, hunt);
            return RequestOk;
        }

        static BasePlayerItem FindMapItem(Character character, LegendaryHuntData data) =>
            character.Inventory.FirstOrDefault(x => x.Template.Id == data.MapItemId);

        public ushort[] GetAvailableLegendary(Character character) =>
            LegendaryHunts.Where(x => FindMapItem(character, x) != null).Select(x => x.Id).ToArray();

        TreasureHunt Build(Character character, sbyte type, int legendaryId, int checkpoints, int stepsPerCheckpoint)
        {
            var map = character.Map;
            if (map == null || !map.Outdoor || map.Position == null)
                return null;

            var hunt = new TreasureHunt { Owner = character, Type = type, LegendaryId = legendaryId, Retries = DigRetries };
            int x = map.Position.X, y = map.Position.Y;

            for (var i = 0; i < checkpoints; i++)
            {
                var steps = GenerateSteps(map.WorldMap, x, y, stepsPerCheckpoint);
                if (steps == null)
                    return null;

                hunt.Checkpoints.Add(new HuntCheckpoint { StartX = x, StartY = y, StartMapId = i == 0 ? map.Id : 0, Steps = steps });
                x = steps.Last().X;
                y = steps.Last().Y;
            }

            return hunt;
        }

        void Begin(Character character, TreasureHunt hunt)
        {
            m_hunts[character.Id] = hunt;
            character.Client?.Send(new TreasureHuntRequestAnswerMessage(hunt.Type, RequestOk));
            Send(hunt);
        }

        // ---- messages ---------------------------------------------------------------------------------

        public void SendHunt(Character character)
        {
            var hunt = Get(character);
            if (hunt != null)
                Send(hunt);
        }

        void Send(TreasureHunt hunt)
        {
            var checkpoint = hunt.Checkpoint;
            hunt.Owner.Client?.Send(new TreasureHuntMessage(
                hunt.Type,
                checkpoint.StartMapId,
                checkpoint.Steps.Take(hunt.Revealed).Select(x => (TreasureHuntStep)new TreasureHuntStepFollowDirection(x.Direction, x.Count)).ToArray(),
                (sbyte)checkpoint.Steps.Count,
                (uint)hunt.Current,
                (uint)hunt.Checkpoints.Count,
                hunt.Retries,
                hunt.Flags.Select(x => new TreasureHuntFlag(x.MapId, x.State)).ToArray()));
        }

        void Finish(TreasureHunt hunt)
        {
            m_hunts.Remove(hunt.Owner.Id);
            hunt.Owner.Client?.Send(new TreasureHuntFinishedMessage(hunt.Type));
        }

        // ---- drapeaux ---------------------------------------------------------------------------------

        public void Flag(Character character, sbyte type, sbyte index)
        {
            var hunt = Get(character);
            void Answer(int result) => character.Client?.Send(new TreasureHuntFlagRequestAnswerMessage(type, (sbyte)result, index));

            if (hunt == null || hunt.Type != type)
            {
                Answer(FlagImpossible);
                return;
            }

            if (index < 0 || index >= hunt.Revealed)
            {
                Answer(FlagWrongIndex);
                return;
            }

            if (index > hunt.Flags.Count)
            {
                Answer(FlagTooMany);
                return;
            }

            var map = character.Map;
            var checkpoint = hunt.Checkpoint;
            var previousX = checkpoint.StartX;
            var previousY = checkpoint.StartY;
            if (index > 0)
            {
                previousX = checkpoint.Steps[index - 1].X;
                previousY = checkpoint.Steps[index - 1].Y;
            }

            if (map == null || (map.Position.X == previousX && map.Position.Y == previousY))
            {
                Answer(FlagSameMap);
                return;
            }

            // reposer un drapeau efface ceux qui le suivent
            hunt.Flags.RemoveRange(index, hunt.Flags.Count - index);
            hunt.Revealed = index + 1;
            hunt.WrongKnown = false;

            var step = checkpoint.Steps[index];
            var correct = map.Outdoor && map.Position.X == step.X && map.Position.Y == step.Y;
            hunt.Flags.Add(new HuntFlag { MapId = map.Id, State = (sbyte)(correct ? 1 : 2) });

            if (correct && index + 1 < checkpoint.Steps.Count)
                hunt.Revealed = index + 2;

            Answer(correct ? FlagOk : FlagWrong);
            Send(hunt);
        }

        public void RemoveFlag(Character character, sbyte type, sbyte index)
        {
            var hunt = Get(character);
            if (hunt == null || hunt.Type != type || index < 0 || index >= hunt.Flags.Count)
                return;

            hunt.Flags.RemoveRange(index, hunt.Flags.Count - index);
            hunt.Revealed = index + 1;
            hunt.WrongKnown = false;
            Send(hunt);
        }

        // ---- creuser ----------------------------------------------------------------------------------

        public void Dig(Character character, sbyte type)
        {
            var hunt = Get(character);
            var client = character.Client;
            if (client == null)
                return;

            if (hunt == null || hunt.Type != type || hunt.FightRunning)
            {
                client.Send(new TreasureHuntDigRequestAnswerMessage(type, 0));
                return;
            }

            var checkpoint = hunt.Checkpoint;
            var last = checkpoint.Steps.Last();
            var map = character.Map;
            var allFlagged = hunt.Flags.Count == checkpoint.Steps.Count && hunt.Flags.All(x => x.State == 1);

            if (!allFlagged)
            {
                // il faut avoir pose tous les drapeaux (donc connaitre tous les indices) avant de creuser
                client.Send(new TreasureHuntDigRequestAnswerMessage(type, DigImpossible));
                return;
            }

            if (map != null && map.Outdoor && map.Position.X == last.X && map.Position.Y == last.Y)
            {
                if (hunt.Current + 1 < hunt.Checkpoints.Count)
                {
                    hunt.Current++;
                    hunt.Checkpoint.StartMapId = map.Id;
                    hunt.Revealed = 1;
                    hunt.Flags.Clear();
                    hunt.WrongKnown = false;
                    client.Send(new TreasureHuntDigRequestAnswerMessage(type, DigNewHint));
                    Send(hunt);
                    return;
                }

                Complete(character, hunt);
                return;
            }

            var wrongFlags = hunt.Flags.Count(x => x.State == 2);

            if (hunt.WrongKnown)
            {
                client.Send(new TreasureHuntDigRequestAnswerMessage(type, DigWrongAndKnown));
                return;
            }

            hunt.WrongKnown = true;
            hunt.Retries--;
            if (hunt.Retries < 0)
            {
                client.Send(new TreasureHuntDigRequestAnswerMessage(type, DigLost));
                Finish(hunt);
                return;
            }

            client.Send(new TreasureHuntDigRequestAnswerFailedMessage(type, DigWrong, (sbyte)wrongFlags));
            client.Send(new TreasureHuntAvailableRetryCountUpdateMessage(type, hunt.Retries));
        }

        public void GiveUp(Character character, sbyte type)
        {
            var hunt = Get(character);
            if (hunt != null && hunt.Type == type && !hunt.FightRunning)
                Finish(hunt);
        }

        // ---- fin de chasse ----------------------------------------------------------------------------

        /// <summary>Formule d'experience des quetes (RoleplayManager.getExperienceReward du client 2.73).</summary>
        public static int ExperienceReward(int playerLevel, int optimalLevel, double xpRatio, double duration)
        {
            const double scaleCap = 1.5, reducedScale = 0.7;
            Func<int, double> fixedReward = level => level * Math.Pow(100 + 2 * level, 2) / 20 * duration * xpRatio;

            if (playerLevel > optimalLevel)
            {
                var rewardLevel = (int)Math.Min(playerLevel, optimalLevel * scaleCap);
                return (int)Math.Floor((1 - reducedScale) * fixedReward(optimalLevel) + reducedScale * fixedReward(rewardLevel));
            }

            return (int)Math.Floor(fixedReward(playerLevel));
        }

        void Complete(Character character, TreasureHunt hunt)
        {
            var client = character.Client;
            client.Send(new TreasureHuntDigRequestAnswerMessage(hunt.Type, DigFinished));

            if (hunt.Type == TypeLegendary)
            {
                StartLegendaryFight(character, hunt);
                return;
            }

            var xp = ExperienceReward(character.Level, character.Level, 1, hunt.Checkpoints.Count);
            var kamas = character.Level * 150 * hunt.Checkpoints.Count;
            character.AddExperience(xp);
            character.Inventory.AddKamas((ulong)kamas);
            character.SendServerMessage("Chasse au trésor terminée : " + xp + " points d'expérience et " + kamas + " kamas.", System.Drawing.Color.Orange);
            Finish(hunt);
        }

        void StartLegendaryFight(Character character, TreasureHunt hunt)
        {
            var data = LegendaryHunts.First(x => x.Id == hunt.LegendaryId);
            var grade = Enumerable.Range(1, 5).Reverse()
                .Select(g => MonsterManager.Instance.GetMonsterGrade(data.MonsterId, g)).FirstOrDefault(g => g != null);

            if (grade == null)
            {
                // monstre absent de la base : la chasse se termine par le coffre
                RewardLegendary(character, hunt, data);
                return;
            }

            hunt.FightRunning = true;
            var position = new ObjectPosition(character.Map, character.Cell, DirectionsEnum.DIRECTION_SOUTH_WEST);
            var fight = Singleton<FightManager>.Instance.CreatePvMFight(character.Map);
            fight.ChallengersTeam.AddFighter(character.CreateFighter(fight.ChallengersTeam));
            fight.DefendersTeam.AddFighter(new MonsterFighter(fight.DefendersTeam, new Monster(grade, new MonsterGroup(0, position))));
            fight.WinnersDetermined += (f, winners, losers, draw) =>
            {
                hunt.FightRunning = false;
                if (!draw && winners == fight.ChallengersTeam)
                    RewardLegendary(character, hunt, data);
                else
                {
                    character.SendServerMessage("La chasse légendaire est perdue.", System.Drawing.Color.OrangeRed);
                    Finish(hunt);
                }
            };
            fight.StartPlacement();

            ContextHandler.HandleGameFightJoinRequestMessage(character.Client,
                new GameFightJoinRequestMessage(character.Fighter.Id, (ushort)fight.Id));
        }

        void RewardLegendary(Character character, TreasureHunt hunt, LegendaryHuntData data)
        {
            var xp = ExperienceReward(character.Level, data.Level, data.XpRatio, 1);
            character.AddExperience(xp);

            var chest = ItemManager.Instance.TryGetTemplate(data.ChestId);
            if (chest != null)
                character.Inventory.AddItem(chest);

            character.SendServerMessage("Chasse légendaire terminée : " + xp + " points d'expérience et un coffre.", System.Drawing.Color.Orange);
            Finish(hunt);
        }

        // ---- aide MJ pour les tests -------------------------------------------------------------------

        /// <summary>Carte d'arrivee de la prochaine etape a valider (ou du creusement), pour l'outil MJ « .hunt goto ».</summary>
        public Map NextTargetMap(Character character, bool wrong = false)
        {
            var hunt = Get(character);
            if (hunt == null)
                return null;

            var checkpoint = hunt.Checkpoint;
            var wrongIndex = hunt.Flags.FindIndex(x => x.State == 2);
            var index = wrongIndex >= 0 ? wrongIndex : Math.Min(hunt.Flags.Count, checkpoint.Steps.Count - 1);
            var step = checkpoint.Steps[index];
            if (!wrong)
                return FindOutdoorMap(character.Map.WorldMap, step.X, step.Y);

            // une carte voisine de l'arrivee qui n'est ni l'arrivee ni le point precedent : pour tester un drapeau faux
            var previous = index == 0 ? new HuntStep { X = checkpoint.StartX, Y = checkpoint.StartY } : checkpoint.Steps[index - 1];
            foreach (var offset in new[] { new[] { 1, 0 }, new[] { -1, 0 }, new[] { 0, 1 }, new[] { 0, -1 } })
            {
                int x = step.X + offset[0], y = step.Y + offset[1];
                if ((x == previous.X && y == previous.Y) || (x == step.X && y == step.Y))
                    continue;

                var map = FindOutdoorMap(character.Map.WorldMap, x, y);
                if (map != null)
                    return map;
            }

            return null;
        }
    }
}
