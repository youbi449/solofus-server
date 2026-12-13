using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Mechanics;
using Stump.Server.WorldServer.AI.Fights.Brain.Custom.Adventurers.Policies;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests.Adventurers
{
    public sealed class RoublardMechanicDecisionTests
    {
        [Theory]
        [InlineData(13444)]
        [InlineData(13471)]
        [InlineData(13435)]
        [InlineData(13474)]
        [InlineData(13436)]
        [InlineData(13478)]
        [InlineData(13491)]
        [InlineData(13486)]
        public void Every273ElementalBombVariantUsesTheBombNetwork(int spellId)
        {
            Assert.True(RoublardAdventurerPolicy.Is273BombSpell(spellId));
        }

        [Theory]
        [InlineData(13432)]
        [InlineData(13470)]
        public void Both273DetonatorVariantsUseTheDetonationMechanic(int spellId)
        {
            Assert.True(RoublardAdventurerPolicy.Is273DetonationSpell(spellId));
        }

        [Fact]
        public void CroisementUsesBombMovementTargeting()
        {
            var policy = new RoublardAdventurerPolicy();
            var candidate = new AdventurerCandidate { SpellId = 13480 };

            Assert.True(policy.AllowsHostileMovementTarget(null, candidate));
        }

        [Fact]
        public void MegabombeIsKeptAsA273RoublardSummon()
        {
            var policy = new RoublardAdventurerPolicy();
            var candidate = new AdventurerCandidate
            {
                SpellId = 13490,
                IsSummon = true
            };

            Assert.False(policy.TryRejectCandidate(null, candidate, out var reason), reason);
        }

        [Theory]
        [InlineData(42d, 42d, 0, true)]
        [InlineData(42d, 42d, 2, true)]
        [InlineData(42d, 42d, 3, false)]
        [InlineData(42d, 84d, 1, false)]
        public void Owned_bomb_explosion_zone_is_forbidden_for_path_generation(
            double fighterId,
            double bombSummonerId,
            int distance,
            bool expected)
        {
            Assert.Equal(
                expected,
                RoublardBombAdvisor.IsOwnedBombExplosionPathHazard(
                    fighterId,
                    bombSummonerId,
                    distance));
        }

        [Theory]
        [InlineData(2, new int[0], false)]
        [InlineData(3, new int[0], true)]
        [InlineData(4, new[] { 2 }, false)]
        [InlineData(4, new[] { 3 }, true)]
        public void Ambulant_transformation_cell_must_be_outside_future_bomb_blast(
            int fighterDistance,
            int[] allyDistances,
            bool expected)
        {
            Assert.Equal(
                expected,
                RoublardAdventurerPolicy.IsAmbulantTransformationBlastSafe(
                    fighterDistance,
                    allyDistances));
        }

        [Fact]
        public void Lethal_detonation_is_accepted()
        {
            var state = new RoublardTacticalState
            {
                ActiveBombs = 2,
                LinkedBombPairs = 1,
                WallCanStillBeExploited = true,
                PreservationValue = 500,
                ImmediateExplosionValue = 320
            };
            var intent = new RoublardMechanicIntent
            {
                Kind = RoublardMechanicIntentKind.Detonate,
                ObservableEffect = true,
                EnemiesHit = 1,
                EstimatedDamage = 320,
                LowestEnemyLife = 300
            };

            var decision = RoublardMechanicDecision.Evaluate(state, intent);

            Assert.True(decision.Accepted, decision.Reason);
            Assert.Equal("detonation lethal", decision.Reason);
            Assert.True(decision.Score >= 3000);
        }

        [Fact]
        public void Detonation_without_effect_is_rejected()
        {
            var decision = RoublardMechanicDecision.Evaluate(
                State(activeBombs: 2, wallExploitable: false),
                Intent(RoublardMechanicIntentKind.Detonate, effect: false));

            Assert.False(decision.Accepted);
            Assert.Equal("no observable effect", decision.Reason);
        }

        [Fact]
        public void Exploitable_wall_is_kept_when_explosion_is_weaker()
        {
            var state = State(activeBombs: 2, wallExploitable: true);
            state.PreservationValue = 600;
            state.ImmediateExplosionValue = 250;
            state.BestDirectDamage = 300;
            state.ExploitableEntryCells = 2;
            state.MovableEnemies = 1;

            var decision = RoublardMechanicDecision.Evaluate(
                state,
                Intent(RoublardMechanicIntentKind.Detonate, enemiesHit: 1, damage: 250, enemyLife: 900));

            Assert.False(decision.Accepted);
            Assert.Equal("detonation is not a finisher", decision.Reason);
        }

        [Fact]
        public void Glyph_detonation_is_accepted_even_when_weaker_than_direct()
        {
            var state = State(activeBombs: 2, wallExploitable: true);
            state.BestDirectDamage = 300;
            var intent = Intent(RoublardMechanicIntentKind.Detonate, enemiesHit: 1, damage: 250, enemyLife: 900);
            intent.EnemiesOnGlyph = 1;

            var decision = RoublardMechanicDecision.Evaluate(state, intent);

            Assert.True(decision.Accepted, decision.Reason);
            Assert.Equal("wall glyph detonation payoff", decision.Reason);
        }

        [Fact]
        public void Healthy_anchor_is_kept_when_network_can_be_improved()
        {
            var state = State(activeBombs: 1, wallExploitable: false);
            state.CanImproveNetwork = true;

            var decision = RoublardMechanicDecision.Evaluate(
                state,
                Intent(RoublardMechanicIntentKind.Detonate, enemiesHit: 1, damage: 180, enemyLife: 900));

            Assert.False(decision.Accepted);
            Assert.Equal("detonation is not a finisher", decision.Reason);
        }

        [Fact]
        public void Unlinked_two_bombs_are_kept_for_a_network_improvement()
        {
            var state = State(activeBombs: 2, wallExploitable: false);
            state.CanImproveNetwork = true;
            state.LinkedBombPairs = 0;

            var decision = RoublardMechanicDecision.Evaluate(
                state,
                Intent(RoublardMechanicIntentKind.Detonate, enemiesHit: 1, damage: 180, enemyLife: 900));

            Assert.False(decision.Accepted);
            Assert.Equal("detonation is not a finisher", decision.Reason);
        }

        [Fact]
        public void Detonation_is_rejected_when_it_hits_the_adventurer_or_an_ally()
        {
            var state = State(activeBombs: 2, wallExploitable: false);
            state.SelfOrAllyInBlast = true;

            var decision = RoublardMechanicDecision.Evaluate(
                state,
                Intent(RoublardMechanicIntentKind.Detonate, enemiesHit: 1, damage: 180, enemyLife: 900));

            Assert.False(decision.Accepted);
            Assert.Equal("detonation risks self or ally", decision.Reason);
        }

        [Fact]
        public void Direct_damage_keeps_the_turn_alive_when_detonation_is_unsafe()
        {
            var state = State(activeBombs: 3, wallExploitable: true);
            state.SelfOrAllyInBlast = true;
            state.ExploitableEntryCells = 1;
            state.MovableEnemies = 1;

            var decision = RoublardMechanicDecision.Evaluate(
                state,
                Intent(RoublardMechanicIntentKind.DirectDamage, damage: 180, enemyLife: 900));

            Assert.True(decision.Accepted, decision.Reason);
            Assert.Equal("direct damage fallback", decision.Reason);
        }

        [Fact]
        public void Full_network_can_use_direct_damage_when_no_bomb_upgrade_remains()
        {
            var state = State(activeBombs: 3, wallExploitable: true);
            state.CanImproveNetwork = false;
            state.ExploitableEntryCells = 1;
            state.MovableEnemies = 1;

            var decision = RoublardMechanicDecision.Evaluate(
                state,
                Intent(RoublardMechanicIntentKind.DirectDamage, damage: 180, enemyLife: 900));

            Assert.True(decision.Accepted, decision.Reason);
            Assert.Equal("direct damage fallback", decision.Reason);
        }

        [Fact]
        public void Lethal_detonation_is_still_rejected_when_it_hits_an_ally()
        {
            var state = State(activeBombs: 2, wallExploitable: false);
            state.SelfOrAllyInBlast = true;

            var decision = RoublardMechanicDecision.Evaluate(
                state,
                Intent(RoublardMechanicIntentKind.Detonate, enemiesHit: 1, damage: 900, enemyLife: 500));

            Assert.False(decision.Accepted);
            Assert.Equal("detonation risks self or ally", decision.Reason);
        }

        [Fact]
        public void Multi_enemy_detonation_is_accepted_when_it_finishes_target()
        {
            var decision = RoublardMechanicDecision.Evaluate(
                State(activeBombs: 3, wallExploitable: true),
                Intent(RoublardMechanicIntentKind.Detonate, enemiesHit: 2, damage: 900, enemyLife: 900));

            Assert.True(decision.Accepted, decision.Reason);
            Assert.Equal("detonation lethal", decision.Reason);
        }

        [Fact]
        public void Full_network_keeps_bombs_when_detonation_is_weaker_than_direct_turn()
        {
            var state = State(activeBombs: 3, wallExploitable: true);
            state.BestDirectDamage = 800;
            var decision = RoublardMechanicDecision.Evaluate(
                state,
                Intent(RoublardMechanicIntentKind.Detonate, enemiesHit: 2, damage: 700, enemyLife: 900));

            Assert.False(decision.Accepted);
            Assert.Equal("detonation is not a finisher", decision.Reason);
        }

        [Fact]
        public void Nonlethal_detonation_is_rejected_when_direct_turn_is_better()
        {
            var state = State(activeBombs: 3, wallExploitable: false);
            state.BestDirectDamage = 200;
            var decision = RoublardMechanicDecision.Evaluate(
                state,
                Intent(RoublardMechanicIntentKind.Detonate, enemiesHit: 1, damage: 180, enemyLife: 900));

            Assert.False(decision.Accepted);
            Assert.Equal("detonation is not a finisher", decision.Reason);
        }

        [Fact]
        public void Nonlethal_detonation_is_rejected_when_it_does_not_beat_direct_turn()
        {
            var state = State(activeBombs: 3, wallExploitable: true);
            state.CanImproveNetwork = false;
            state.PreservationValue = 100;
            state.ImmediateExplosionValue = 700;
            state.BestDirectDamage = 800;

            var decision = RoublardMechanicDecision.Evaluate(
                state,
                Intent(RoublardMechanicIntentKind.Detonate, enemiesHit: 1, damage: 700, enemyLife: 900));

            Assert.False(decision.Accepted);
            Assert.Equal("detonation is not a finisher", decision.Reason);
        }

        [Fact]
        public void Full_safe_network_detonates_when_bomb_damage_beats_direct_fallback()
        {
            var state = State(activeBombs: 3, wallExploitable: true);
            state.CanImproveNetwork = false;
            state.BestDirectDamage = 500;

            var decision = RoublardMechanicDecision.Evaluate(
                state,
                Intent(RoublardMechanicIntentKind.Detonate, enemiesHit: 1, damage: 1200, enemyLife: 5000));

            Assert.True(decision.Accepted, decision.Reason);
            Assert.Equal("detonation beats direct fallback", decision.Reason);
        }

        [Fact]
        public void Two_bomb_wall_detonates_when_it_beats_direct_fallback()
        {
            var state = State(activeBombs: 2, wallExploitable: true);
            state.CanImproveNetwork = false;
            state.BestDirectDamage = 500;

            var decision = RoublardMechanicDecision.Evaluate(
                state,
                Intent(RoublardMechanicIntentKind.Detonate, enemiesHit: 1, damage: 1200, enemyLife: 5000));

            Assert.True(decision.Accepted, decision.Reason);
            Assert.Equal("detonation beats direct fallback", decision.Reason);
        }

        [Fact]
        public void Threatened_bombs_do_not_override_finisher_only_detonation()
        {
            var state = State(activeBombs: 2, wallExploitable: true);
            state.ThreatenedBombs = 2;
            state.BestDirectDamage = 300;

            var decision = RoublardMechanicDecision.Evaluate(
                state,
                Intent(RoublardMechanicIntentKind.Detonate, enemiesHit: 1, damage: 200, enemyLife: 900));

            Assert.False(decision.Accepted);
            Assert.Equal("detonation is not a finisher", decision.Reason);
        }

        [Fact]
        public void Bomb_anchor_or_wall_improvement_is_accepted()
        {
            var decision = RoublardMechanicDecision.Evaluate(
                State(activeBombs: 1, wallExploitable: false),
                Intent(RoublardMechanicIntentKind.PlaceBomb, before: 120, after: 420));

            Assert.True(decision.Accepted, decision.Reason);
            Assert.Equal("bomb improves network", decision.Reason);
        }

        [Theory]
        [InlineData(true, 2, 8, 5, true)]
        [InlineData(false, 2, 8, 5, false)]
        [InlineData(true, 0, 8, 5, false)]
        [InlineData(true, 2, 5, 5, false)]
        [InlineData(true, 2, 5, 7, false)]
        public void Progressive_wall_control_requires_a_preserved_wall_closer_to_the_enemy(
            bool bombsMoved,
            int projectedWallCells,
            int distanceBefore,
            int distanceAfter,
            bool expected)
        {
            Assert.Equal(
                expected,
                RoublardWallControlGeometry.IsProgressiveWallImprovement(
                    bombsMoved,
                    projectedWallCells,
                    distanceBefore,
                    distanceAfter));
        }

        [Theory]
        [InlineData(true, 9, 6, true)]
        [InlineData(false, 9, 6, false)]
        [InlineData(true, 6, 6, false)]
        [InlineData(true, 6, 8, false)]
        public void Progressive_network_control_requires_a_bomb_closer_to_the_enemy(
            bool bombsMoved,
            int distanceBefore,
            int distanceAfter,
            bool expected)
        {
            Assert.Equal(
                expected,
                RoublardWallControlGeometry.IsProgressiveNetworkImprovement(
                    bombsMoved,
                    distanceBefore,
                    distanceAfter));
        }

        [Theory]
        [InlineData(false, true, 2, 5, false)]
        [InlineData(true, false, 2, 5, false)]
        [InlineData(true, true, 6, 5, false)]
        [InlineData(true, true, 2, 5, true)]
        public void Wall_control_projects_only_a_pushable_aligned_bomb_in_range(
            bool canBePushed,
            bool aligned,
            int distance,
            int maxDistance,
            bool expected)
        {
            Assert.Equal(
                expected,
                RoublardWallControlGeometry.CanProjectBombMovement(
                    canBePushed,
                    aligned,
                    distance,
                    maxDistance));
        }

        [Fact]
        public void First_bomb_starts_the_network_even_without_immediate_enemy_pressure()
        {
            var decision = RoublardMechanicDecision.Evaluate(
                State(activeBombs: 0, wallExploitable: false),
                Intent(RoublardMechanicIntentKind.PlaceBomb, before: 0, after: 0));

            Assert.True(decision.Accepted, decision.Reason);
            Assert.Equal("bomb starts network", decision.Reason);
        }

        [Fact]
        public void Bomb_placement_is_rejected_when_projected_network_hits_self_or_ally()
        {
            var intent = Intent(RoublardMechanicIntentKind.PlaceBomb, before: 0, after: 500);
            intent.ProjectedSelfOrAllyInBlast = true;

            var decision = RoublardMechanicDecision.Evaluate(
                State(activeBombs: 2, wallExploitable: false),
                intent);

            Assert.False(decision.Accepted);
            Assert.Equal("bomb placement risks self or ally", decision.Reason);
        }

        [Fact]
        public void EntourloupeIsRejectedOnlyWhenProjectedWallHitsCasterOrAlly()
        {
            Assert.True(RoublardMechanicDecision.IsUnsafeEntourloupe(new short[] { 20, 21 }, 20, new short[0]));
            Assert.True(RoublardMechanicDecision.IsUnsafeEntourloupe(new short[] { 20, 21 }, 30, new short[] { 21 }));
            Assert.False(RoublardMechanicDecision.IsUnsafeEntourloupe(new short[] { 20, 21 }, 30, new short[] { 31 }));
        }

        [Fact]
        public void NonlethalDirectDamageDoesNotDestroyWallReservedForRoublabot()
        {
            Assert.True(RoublardMechanicDecision.ShouldPreserveWallForRoublabot(true, false, true));
            Assert.False(RoublardMechanicDecision.ShouldPreserveWallForRoublabot(true, true, true));
            Assert.False(RoublardMechanicDecision.ShouldPreserveWallForRoublabot(false, false, true));
        }

        [Fact]
        public void Bomb_is_not_added_while_an_ally_is_inside_owned_wall()
        {
            var state = State(activeBombs: 2, wallExploitable: true);
            state.SelfOrAllyInWall = true;

            var decision = RoublardMechanicDecision.Evaluate(
                state,
                Intent(RoublardMechanicIntentKind.PlaceBomb, before: 200, after: 800));

            Assert.False(decision.Accepted);
            Assert.Equal("ally inside owned bomb wall", decision.Reason);
        }

        [Fact]
        public void Redundant_bomb_without_enemy_plan_is_rejected()
        {
            var decision = RoublardMechanicDecision.Evaluate(
                State(activeBombs: 2, wallExploitable: false),
                Intent(RoublardMechanicIntentKind.PlaceBomb, before: 300, after: 300));

            Assert.False(decision.Accepted);
            Assert.Equal("bomb does not improve network", decision.Reason);
        }

        [Fact]
        public void Threatened_bomb_is_allowed_during_rebuild_only_with_a_better_follow_up()
        {
            var stable = State(activeBombs: 2, wallExploitable: true);
            var threatened = Intent(RoublardMechanicIntentKind.PlaceBomb, before: 300, after: 800);
            threatened.ProjectedBombThreatened = true;
            threatened.ProjectedFollowUpDamage = 600;

            Assert.Equal(
                "new bomb is immediately threatened",
                RoublardMechanicDecision.Evaluate(stable, threatened).Reason);

            stable.RebuildingNetwork = true;
            stable.BestDirectDamage = 200;
            var accepted = RoublardMechanicDecision.Evaluate(stable, threatened);

            Assert.True(accepted.Accepted, accepted.Reason);
        }

        [Fact]
        public void Second_bomb_that_creates_the_first_wall_is_kept_even_when_threatened()
        {
            var state = State(activeBombs: 1, wallExploitable: false);
            state.RebuildingNetwork = true;
            state.BestDirectDamage = 220;

            var intent = Intent(RoublardMechanicIntentKind.PlaceBomb, before: 0, after: 500);
            intent.ProjectedBombThreatened = true;
            intent.ProjectedFollowUpDamage = 0;

            var decision = RoublardMechanicDecision.Evaluate(state, intent);

            Assert.True(decision.Accepted, decision.Reason);
            Assert.Equal("bomb creates first wall", decision.Reason);
        }

        [Fact]
        public void Enemy_move_into_wall_is_accepted_but_aesthetic_move_is_rejected()
        {
            var state = State(activeBombs: 2, wallExploitable: true);
            var useful = RoublardMechanicDecision.Evaluate(
                state,
                Intent(RoublardMechanicIntentKind.MoveEnemy, before: 250, after: 700));
            var aesthetic = RoublardMechanicDecision.Evaluate(
                state,
                Intent(RoublardMechanicIntentKind.MoveEnemy, before: 250, after: 260));

            Assert.True(useful.Accepted, useful.Reason);
            Assert.False(aesthetic.Accepted);
            Assert.Equal("enemy move has no wall payoff", aesthetic.Reason);
        }

        [Fact]
        public void Botte_can_break_enemy_contact_without_an_existing_wall()
        {
            var escape = Intent(RoublardMechanicIntentKind.MoveEnemy, before: 0, after: 0);
            escape.BreaksEnemyContact = true;

            var decision = RoublardMechanicDecision.Evaluate(
                State(activeBombs: 1, wallExploitable: false),
                escape);

            Assert.True(decision.Accepted, decision.Reason);
            Assert.Equal("enemy displacement escapes contact", decision.Reason);
        }

        [Fact]
        public void Bomb_move_requires_concrete_gain()
        {
            var state = State(activeBombs: 2, wallExploitable: true);
            var useful = RoublardMechanicDecision.Evaluate(
                state,
                Intent(RoublardMechanicIntentKind.MoveBomb, before: 300, after: 520));
            var useless = RoublardMechanicDecision.Evaluate(
                state,
                Intent(RoublardMechanicIntentKind.MoveBomb, before: 300, after: 300));

            Assert.True(useful.Accepted, useful.Reason);
            Assert.False(useless.Accepted);
            Assert.Equal("bomb move has no concrete gain", useless.Reason);
        }

        [Fact]
        public void Bomb_move_is_rejected_when_it_keeps_self_inside_the_blast()
        {
            var state = State(activeBombs: 2, wallExploitable: false);
            state.SelfOrAllyInBlast = true;
            var intent = Intent(RoublardMechanicIntentKind.MoveBomb, before: 100, after: 800);
            intent.SpellId = 13439;
            intent.ImprovesBlastSafety = false;

            var decision = RoublardMechanicDecision.Evaluate(state, intent);

            Assert.False(decision.Accepted);
            Assert.Equal("bomb move risks self or ally", decision.Reason);
        }

        [Fact]
        public void Wall_crossing_or_illegal_destination_is_rejected()
        {
            var crossing = Intent(RoublardMechanicIntentKind.MoveEnemy, before: 100, after: 800);
            crossing.CrossesOrBreaksWall = true;
            var illegal = Intent(RoublardMechanicIntentKind.MoveBomb, before: 100, after: 800);
            illegal.DestinationIsLegal = false;

            Assert.Equal("action crosses or breaks allied wall", RoublardMechanicDecision.Evaluate(State(), crossing).Reason);
            Assert.Equal("illegal final cell", RoublardMechanicDecision.Evaluate(State(), illegal).Reason);
        }

        [Fact]
        public void Missing_line_of_sight_or_action_points_is_rejected()
        {
            var noLos = Intent(RoublardMechanicIntentKind.MoveEnemy, before: 100, after: 800);
            noLos.HasLineOfSight = false;
            var noAp = Intent(RoublardMechanicIntentKind.MoveEnemy, before: 100, after: 800);
            noAp.ApCost = 3;
            var state = State();
            state.AvailableAp = 2;

            Assert.Equal("missing line of sight", RoublardMechanicDecision.Evaluate(State(), noLos).Reason);
            Assert.Equal("not enough AP", RoublardMechanicDecision.Evaluate(state, noAp).Reason);
        }

        [Fact]
        public void Missing_movement_points_is_rejected()
        {
            var state = State();
            state.AvailableMp = 1;
            var intent = Intent(RoublardMechanicIntentKind.MoveEnemy, before: 100, after: 800);
            intent.MpCost = 2;

            var decision = RoublardMechanicDecision.Evaluate(state, intent);

            Assert.False(decision.Accepted);
            Assert.Equal("not enough MP", decision.Reason);
        }

        [Fact]
        public void Powder_or_shield_needs_proven_value()
        {
            var state = State(activeBombs: 2, wallExploitable: true);
            var useful = RoublardMechanicDecision.Evaluate(
                state,
                Intent(RoublardMechanicIntentKind.ProtectBomb, before: 300, after: 450));
            var useless = RoublardMechanicDecision.Evaluate(
                state,
                Intent(RoublardMechanicIntentKind.ProtectBomb, before: 300, after: 300));

            Assert.True(useful.Accepted, useful.Reason);
            Assert.False(useless.Accepted);
            Assert.Equal("protection has no proven value", useless.Reason);
        }

        [Fact]
        public void Direct_damage_is_fallback_when_setup_is_not_profitable()
        {
            var noSetup = State(activeBombs: 0, wallExploitable: false);
            var usefulWall = State(activeBombs: 2, wallExploitable: true);
            usefulWall.ExploitableEntryCells = 1;
            usefulWall.MovableEnemies = 1;

            var fallback = RoublardMechanicDecision.Evaluate(
                noSetup,
                Intent(RoublardMechanicIntentKind.DirectDamage, damage: 200, enemyLife: 900));
            var wallGeometry = RoublardMechanicDecision.Evaluate(
                usefulWall,
                Intent(RoublardMechanicIntentKind.DirectDamage, damage: 200, enemyLife: 900));

            Assert.True(fallback.Accepted, fallback.Reason);
            Assert.True(wallGeometry.Accepted, wallGeometry.Reason);
            Assert.Equal("direct damage fallback", wallGeometry.Reason);
        }

        [Fact]
        public void Wall_control_is_not_deferred_when_botte_can_be_paid_this_turn()
        {
            Assert.False(RoublardAdventurerPolicy.ShouldDeferWallControlToNextTurn(7, 2, 2));
            Assert.True(RoublardAdventurerPolicy.ShouldDeferWallControlToNextTurn(1, 2, 2));
            Assert.True(RoublardAdventurerPolicy.ShouldDeferWallControlToNextTurn(7, 0, 0));
        }

        [Theory]
        [InlineData(0, true)]
        [InlineData(1, false)]
        [InlineData(900, false)]
        public void Movement_only_wall_preparation_waits_until_direct_damage_is_spent(
            int reachableDirectTurnDamage,
            bool expected)
        {
            Assert.Equal(
                expected,
                RoublardAdventurerPolicy.ShouldCollectMovementOnlyWallPreparation(
                    reachableDirectTurnDamage));
        }

        [Fact]
        public void Nonlethal_direct_damage_is_rejected_when_a_safe_bomb_action_exists()
        {
            var state = State(activeBombs: 1, wallExploitable: false);
            state.HasSafeUsefulBombAction = true;

            var decision = RoublardMechanicDecision.Evaluate(
                state,
                Intent(RoublardMechanicIntentKind.DirectDamage, damage: 600, enemyLife: 900));

            Assert.False(decision.Accepted);
            Assert.Equal("safe bomb action has priority", decision.Reason);
        }

        [Fact]
        public void Verified_wall_entry_is_kept_before_a_nonlethal_detonation()
        {
            var wallEntry = new AdventurerCandidate
            {
                SpellId = 13434,
                Priority = AdventurerCandidatePriority.BombWall,
                MechanicPayoffReason = "enemy_into_wall"
            };
            var nonlethalDetonation = new AdventurerCandidate
            {
                SpellId = 13432,
                Priority = AdventurerCandidatePriority.BombWall,
                MechanicPayoffReason = "bomb wall reaction beats direct fallback"
            };
            var lethalDetonation = new AdventurerCandidate
            {
                SpellId = 13432,
                Priority = AdventurerCandidatePriority.Kill,
                MechanicPayoffReason = "detonation lethal"
            };

            var ranked = new RoublardAdventurerPolicy().ApplyBombFirstPreference(
                new[] { nonlethalDetonation, wallEntry, lethalDetonation });

            Assert.Contains(wallEntry, ranked);
            Assert.DoesNotContain(nonlethalDetonation, ranked);
            Assert.Contains(lethalDetonation, ranked);
        }

        [Fact]
        public void Verified_wall_entry_beats_defensive_entourloupe_escape()
        {
            var wallEntry = new AdventurerCandidate
            {
                SpellId = 13434,
                Priority = AdventurerCandidatePriority.BombWall,
                MechanicPayoffReason = "enemy_into_wall"
            };
            var escape = new AdventurerCandidate
            {
                SpellId = 13439,
                Priority = AdventurerCandidatePriority.BombWall,
                MechanicPayoffReason = "entourloupe escapes into a safe bomb"
            };

            var ranked = new RoublardAdventurerPolicy().ApplyBombFirstPreference(
                new[] { escape, wallEntry });

            Assert.Contains(wallEntry, ranked);
            Assert.DoesNotContain(escape, ranked);
        }

        [Fact]
        public void Glyph_detonation_is_kept_when_the_enemy_is_already_on_the_wall()
        {
            var wallEntry = new AdventurerCandidate
            {
                SpellId = 13434,
                Priority = AdventurerCandidatePriority.BombWall,
                MechanicPayoffReason = "enemy_into_wall"
            };
            var glyphDetonation = new AdventurerCandidate
            {
                SpellId = 13432,
                Priority = AdventurerCandidatePriority.BombWall,
                MechanicPayoffReason = "wall glyph detonation payoff"
            };

            var ranked = new RoublardAdventurerPolicy().ApplyBombFirstPreference(
                new[] { glyphDetonation, wallEntry });

            Assert.Contains(glyphDetonation, ranked);
            Assert.DoesNotContain(wallEntry, ranked);
        }

        [Fact]
        public void Ranked_bomb_action_removes_only_nonlethal_direct_attacks()
        {
            var bomb = new AdventurerCandidate
            {
                SpellId = 13444,
                Priority = AdventurerCandidatePriority.BombWall,
                MechanicPayoffReason = "bomb creates first wall"
            };
            var nonlethalDirect = new AdventurerCandidate
            {
                SpellId = 13433,
                IsDamage = true,
                EstimatedDamage = 600,
                TargetLifePoints = 900
            };
            var lethalDirect = new AdventurerCandidate
            {
                SpellId = 13433,
                IsDamage = true,
                EstimatedDamage = 900,
                TargetLifePoints = 900
            };

            var ranked = new RoublardAdventurerPolicy().ApplyRankedCandidatePolicy(
                null,
                new[] { bomb, nonlethalDirect, lethalDirect });

            Assert.Contains(bomb, ranked);
            Assert.DoesNotContain(nonlethalDirect, ranked);
            Assert.Contains(lethalDirect, ranked);
        }

        [Fact]
        public void ABombAlreadyCastDoesNotForbidTheRemainingDirectAttacks()
        {
            var nonlethalDirect = new AdventurerCandidate
            {
                SpellId = 13433,
                IsDamage = true,
                EstimatedDamage = 600,
                TargetLifePoints = 900
            };
            var lethalDirect = new AdventurerCandidate
            {
                SpellId = 13433,
                IsDamage = true,
                EstimatedDamage = 900,
                TargetLifePoints = 900
            };

            // The bomb was cast earlier this round and no bomb or wall action
            // survived the ranking. The Roublard still has the AP it did not
            // spend on the bomb, so both attacks stay playable.
            var ranked = new RoublardAdventurerPolicy().ApplyBombFirstPreference(
                new[] { nonlethalDirect, lethalDirect });

            Assert.Contains(nonlethalDirect, ranked);
            Assert.Contains(lethalDirect, ranked);
            Assert.Null(nonlethalDirect.RejectionReason);
        }

        [Theory]
        [InlineData(true, 0, "movement opens verified bomb wall control", true)]
        [InlineData(false, 0, "movement opens verified bomb wall control", false)]
        [InlineData(true, 1, "movement opens verified bomb wall control", false)]
        [InlineData(true, 0, "other movement", false)]
        public void VerifiedWallPreparationEndsTheTurnBeforeDirectFallback(
            bool moved,
            int executedSpells,
            string payoffReason,
            bool expected)
        {
            Assert.Equal(
                expected,
                RoublardAdventurerPolicy.ShouldEndTurnAfterWallPreparation(
                    moved,
                    executedSpells,
                    payoffReason));
        }

        [Fact]
        public void Contact_enemy_can_be_damaged_when_no_wall_action_is_better()
        {
            var state = State(activeBombs: 1, wallExploitable: false);
            var intent = Intent(RoublardMechanicIntentKind.DirectDamage, damage: 180, enemyLife: 900);

            var decision = RoublardMechanicDecision.Evaluate(state, intent);

            Assert.True(decision.Accepted, decision.Reason);
            Assert.Equal("direct damage fallback", decision.Reason);
        }

        [Fact]
        public void Damage_movement_spell_keeps_its_hit_when_displacement_has_no_wall_payoff()
        {
            var intent = Intent(
                RoublardMechanicIntentKind.MoveEnemy,
                damage: 180,
                enemyLife: 900,
                before: 250,
                after: 260);

            var decision = RoublardMechanicDecision.Evaluate(
                State(activeBombs: 2, wallExploitable: true),
                intent);

            Assert.True(decision.Accepted, decision.Reason);
            Assert.Equal("direct damage fallback", decision.Reason);
        }

        private static RoublardTacticalState State(int activeBombs = 0, bool wallExploitable = false)
        {
            return new RoublardTacticalState
            {
                ActiveBombs = activeBombs,
                LinkedBombPairs = activeBombs >= 2 ? 1 : 0,
                WallCanStillBeExploited = wallExploitable,
                AvailableAp = 12,
                AvailableMp = 6
            };
        }

        private static RoublardMechanicIntent Intent(
            RoublardMechanicIntentKind kind,
            bool effect = true,
            int enemiesHit = 0,
            int damage = 0,
            int enemyLife = 0,
            int before = 0,
            int after = 0)
        {
            return new RoublardMechanicIntent
            {
                Kind = kind,
                ObservableEffect = effect,
                EnemiesHit = enemiesHit,
                EstimatedDamage = damage,
                LowestEnemyLife = enemyLife,
                DangerBefore = before,
                DangerAfter = after
            };
        }
    }
}
