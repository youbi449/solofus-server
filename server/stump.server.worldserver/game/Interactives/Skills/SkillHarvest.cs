using System;
using System.Drawing;
using Stump.DofusProtocol.Enums;
using Stump.Server.WorldServer.Database.Interactives;
using Stump.Server.WorldServer.Database.Items.Templates;
using Stump.Server.WorldServer.Game.Actors.RolePlay.Characters;
using Stump.Server.WorldServer.Game.Items;
using Stump.Server.WorldServer.Handlers.Inventory;
using Stump.Core.Mathematics;
using Stump.Core.Timers;
using Stump.DofusProtocol.Types;
using Stump.Server.WorldServer.Game.Jobs;
using Stump.Server.WorldServer.Game.Items.Player;
using Stump.Server.WorldServer.Game.Interactives.Skills.ResourceProtectors;

namespace Stump.Server.WorldServer.Game.Interactives.Skills
{
    public class SkillHarvest : Skill, ISkillWithAgeBonus
    {
        // 1 étoile affichée = 20% AgeBonus (client: starBonus / 20).
        // 1 étoile par semaine => 7 * 24 * 3600 / 20 = 30240 secondes par %.
        // Game rules: hardcoded on purpose, not configurable.
        public static int StarsBonusRate = 30240;

        public const int MinimumStarsBonusRate = 30240;

        internal static int EffectiveStarsBonusRate =>
            StarsBonusRate < MinimumStarsBonusRate ? MinimumStarsBonusRate : StarsBonusRate;

        public static short StarsBonusLimit = 200;

        public const short ClientStarsBonusLimit = 200;

        public static int HarvestTime = 3000;

        // ===========================================
        // NOUVELLE FORMULE DE RESPAWN PAR RESSOURCE
        // Formule: BaseRegrowTime + TimePerLevel * (LevelMin ^ LevelExponent)
        // Puis multiplié par le JobMultiplier du métier
        // ===========================================

        // Mode compatibilité: si true, utilise LegacyRegrowTime pour tout
        public static bool UseLegacyRegrowTime = false;

        public static int LegacyRegrowTime = 300000;       // 5 minutes (ancien défaut)

        // Paramètres de la formule
        public static int BaseRegrowTime = 300000;          // 5 minutes de base (minimum absolu)

        public static int TimePerLevel = 3000;              // 3 secondes par facteur de niveau

        public static double LevelExponent = 1.3;           // Courbe sub-quadratique

        public static int MinRegrowTime = 300000;           // Plancher 5 minutes

        public static int MaxRegrowTime = 3600000;          // Plafond 60 minutes

        // Multiplicateurs par métier
        public static double FarmerMultiplier = 0.5;        // Céréales: repousse rapide

        public static double LumberjackMultiplier = 1.2;    // Bois: modéré

        public static double MinerMultiplier = 2.0;         // Minerais: plus lent

        public static double FisherMultiplier = 1.5;        // Poissons: rotation lente

        public static double HunterMultiplier = 1.0;        // Viande: standard

        public static double AlchemistMultiplier = 0.8;     // Plantes: assez rapide

        public static double DefaultJobMultiplier = 1.0;    // Fallback

        ItemTemplate m_harvestedItem;
        private TimedTimerEntry m_regrowTimer;

        public SkillHarvest(int id, InteractiveSkillTemplate skillTemplate, InteractiveObject interactiveObject)
            : base(id, skillTemplate, interactiveObject)
        {
            m_harvestedItem = ItemManager.Instance.TryGetTemplate(SkillTemplate.GatheredRessourceItem);
            CreationDate = DateTime.Now;

            if (m_harvestedItem == null)
                throw new Exception($"Harvested item {SkillTemplate.GatheredRessourceItem} doesn't exist");
        }

        public bool Harvested => HarvestedSince.HasValue && (DateTime.Now - HarvestedSince).Value.TotalMilliseconds < GetRegrowTime();

        public DateTime CreationDate
        {
            get;
            private set;
        }

        public DateTime EnabledSince => HarvestedSince.HasValue
            ? HarvestedSince.Value + TimeSpan.FromMilliseconds(GetRegrowTime())
            : CreationDate;

        public DateTime? HarvestedSince
        {
            get;
            private set;
        }


        public short AgeBonus
        {
            get
            {
                // The client accepts -1 as the unavailable/regrowing sentinel, but rejects lower values.
                if (Harvested)
                    return -1;

                var bonus = (DateTime.Now - EnabledSince).TotalSeconds / EffectiveStarsBonusRate;

                if (bonus > StarsBonusLimit)
                    bonus = StarsBonusLimit;

                return (short)bonus;
            }
            set { HarvestedSince = DateTime.Now - TimeSpan.FromMilliseconds(GetRegrowTime()) - TimeSpan.FromSeconds(value * EffectiveStarsBonusRate); }
        }


        public override int GetDuration(Character character, bool forNetwork = false) => HarvestTime;

        public override bool IsEnabled(Character character)
            => base.IsEnabled(character) && !Harvested && character.Jobs[SkillTemplate.ParentJobId].Level >= SkillTemplate.LevelMin;

        public override int StartExecute(Character character)
        {
            InteractiveObject.SetInteractiveState(InteractiveStateEnum.STATE_ANIMATED);

            base.StartExecute(character);

            return GetDuration(character);
        }

        public override void EndExecute(Character character)
        {
            var count = RollHarvestedItemCount(character);
            var bonus = (int)Math.Floor(count * (AgeBonus / 100d));

            SetHarvested();

            InteractiveObject.SetInteractiveState(InteractiveStateEnum.STATE_ACTIVATED);

            if (character.Inventory.IsFull(m_harvestedItem, count))
            {
                character.SendServerMessage("Votre inventaire est plein. Votre récolte est perdue.", Color.Red);

                base.EndExecute(character);
                return;
            }

            character.Inventory.AddItem(m_harvestedItem, count + bonus);
            InventoryHandler.SendObtainedItemWithBonusMessage(character.Client, m_harvestedItem, count, bonus);

            if (SkillTemplate.ParentJobId != 1)
            {
                var xp = JobManager.Instance.GetHarvestJobXp(
                    SkillTemplate.ParentJobId,
                    (int)SkillTemplate.LevelMin,
                    character.Jobs[SkillTemplate.ParentJobId].Level);
                character.Jobs[SkillTemplate.ParentJobId].Experience += xp * (long)Rates.JobXpRate;
            }

            character.OnHarvestItem(m_harvestedItem, count + bonus);

            base.EndExecute(character);
            ResourceProtectorService.TryStartFight(character, m_harvestedItem.Id, SkillTemplate.ParentJobId,
                character.Jobs[SkillTemplate.ParentJobId].Level);
        }

        public override void CancelExecute(Character character)
        {
            // The resource was only marked animated while the delayed harvest
            // was running. Leaving the map cancels the action, so it must remain
            // harvestable when the player returns.
            if (InteractiveObject.State == InteractiveStateEnum.STATE_ANIMATED)
                InteractiveObject.SetInteractiveState(InteractiveStateEnum.STATE_NORMAL);
        }

        public void SetHarvested()
        {
            HarvestedSince = DateTime.Now;
            InteractiveObject.Map.Refresh(InteractiveObject);
            m_regrowTimer = InteractiveObject.Area.CallDelayed(GetRegrowTime(), Regrow);
        }

        /// <summary>
        /// Calcule le temps de respawn pour CETTE ressource spécifique.
        /// Formule: BaseRegrowTime + TimePerLevel * (LevelMin ^ LevelExponent)
        /// Puis multiplié par le JobMultiplier du métier.
        /// </summary>
        public int GetRegrowTime()
        {
            if (UseLegacyRegrowTime)
                return LegacyRegrowTime;

            int levelMin = Math.Max(1, (int)SkillTemplate.LevelMin);
            double timeMs = BaseRegrowTime + TimePerLevel * Math.Pow(levelMin, LevelExponent);
            timeMs *= GetJobMultiplier();
            return (int)Math.Max(MinRegrowTime, Math.Min(MaxRegrowTime, timeMs));
        }

        private double GetJobMultiplier()
        {
            switch ((JobEnum)SkillTemplate.ParentJobId)
            {
                case JobEnum.PAYSAN:
                    return FarmerMultiplier;
                case JobEnum.BUCHERON:
                    return LumberjackMultiplier;
                case JobEnum.MINEUR:
                    return MinerMultiplier;
                case JobEnum.PECHEUR:
                    return FisherMultiplier;
                case JobEnum.CHASSEUR:
                    return HunterMultiplier;
                case JobEnum.ALCHIMISTE:
                    return AlchemistMultiplier;
                default:
                    return DefaultJobMultiplier;
            }
        }

        public void Regrow()
        {
            if (m_regrowTimer != null)
            {
                m_regrowTimer.Stop();
                m_regrowTimer = null;
            }

            InteractiveObject.Map.Refresh(InteractiveObject);
            InteractiveObject.SetInteractiveState(InteractiveStateEnum.STATE_NORMAL);
        }

        int RollHarvestedItemCount(Character character)
        {
            var job = character.Jobs[SkillTemplate.ParentJobId];
            var minMax = JobManager.Instance.GetHarvestItemMinMax(job.Template, job.Level, SkillTemplate);
            return new CryptoRandom().Next(minMax.First, minMax.Second + 1);
        }
    }
}
