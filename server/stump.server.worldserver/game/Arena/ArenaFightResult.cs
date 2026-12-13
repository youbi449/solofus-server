using Stump.DofusProtocol.Enums;
using Stump.DofusProtocol.Types;
using Stump.Server.WorldServer.Game.Actors.Fight;
using Stump.Server.WorldServer.Game.Bounties;
using Stump.Server.WorldServer.Game.Fights.Results;
using Stump.Server.WorldServer.Game.Fights.Teams;
using Stump.Server.WorldServer.Game.PvP;
using Stump.Server.WorldServer.Handlers.Characters;
using Stump.Server.WorldServer.Handlers.Inventory;
using System;
using System.Collections.Generic;
using System.Linq;
using NLog;
using FightLoot = Stump.Server.WorldServer.Game.Fights.Results.FightLoot;

namespace Stump.Server.WorldServer.Game.Arena
{
    public class ArenaFightResult : FightResult<CharacterFighter>
    {
        private static readonly Logger logger = LogManager.GetCurrentClassLogger();

        public ArenaFightResult(CharacterFighter fighter, FightOutcomeEnum outcome, FightLoot loot, int rank, bool showLoot = true)
            : base(fighter, outcome, loot)
        {
            Rank = rank;
            ShowLoot = showLoot;
        }

        public override bool CanLoot(FightTeam team) => Outcome == FightOutcomeEnum.RESULT_VICTORY && !Fighter.HasLeft() && ShowLoot;

        public int Rank
        {
            get;
        }

        public bool ShowLoot
        {
            get;
        }

        public override FightResultListEntry GetFightResultListEntry()
        {
            var amount = 0;
            ulong kamas = 0;
            var experience = 0;
            var additionalDatas = new List<FightResultAdditionalData>();

            if (CanLoot(Fighter.Team))
            {
                amount = Fighter.Character.ComputeWonArenaCaliston();
                kamas = Fighter.Character.ComputeWonArenaKamas();
                experience = Fighter.Character.ComputeWonArenaExp(Fighter.Character.ArenaMode);

                additionalDatas.Add(new FightResultExperienceData(true, Fighter.Character.Level != 200,
                    Fighter.Character.Level != 200, true, false, false, false,
                    (ulong)Fighter.Character.Experience, (ulong)Fighter.Character.LowerBoundExperience,
                    (ulong)Fighter.Character.UpperBoundExperience, (ulong)experience, 0, 0, 1));
            }

            var items = amount > 0
                ? new[] { new FightLootObject(12736, amount, 0) }
                : new FightLootObject[0];

            var loot = new DofusProtocol.Types.FightLoot(items, kamas);

            return new FightResultPlayerListEntry((ushort)Outcome, 0, loot, Id, Alive, (ushort)Level,
                additionalDatas.ToArray());
        }

        public override void Apply()
        {
            var reward = CanLoot(Fighter.Team);
            var tokens = reward ? Fighter.Character.ComputeWonArenaCaliston() : 0;
            var kamas = reward ? Fighter.Character.ComputeWonArenaKamas() : 0;
            var experience = reward ? Fighter.Character.ComputeWonArenaExp(Fighter.Character.ArenaMode) : 0;

            Fighter.Character.UpdateArenaProperties(Rank, reward, Fighter.Character.ArenaMode);
            if (reward)
                BountyContractLifecycle.Instance.Progress(Fighter.Character,
                    BountyProgressEvent.KolizeumWin(Fighter.Character.ArenaMode));

            CharacterHandler.SendCharacterStatsListMessage(Fighter.Character.Client);
            InventoryHandler.SendInventoryContentMessage(Fighter.Character.Client);

            logger.Info("[ArenaAdventurer] Arena result applied character={0} outcome={1} reward={2} mode={3} rank={4} tokens={5} kamas={6} xp={7}",
                Fighter.Character.Name, Outcome, reward, Fighter.Character.ArenaMode, Rank, tokens, kamas, experience);
        }
    }
}
