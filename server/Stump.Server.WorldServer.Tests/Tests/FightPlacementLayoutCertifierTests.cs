using System.Linq;
using Stump.Server.WorldServer.Game.Fights.Placement;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public sealed class FightPlacementLayoutCertifierTests
    {
        private static readonly short[] LeftZone = { 0, 1, 2, 3, 4, 5, 6, 7 };
        private static readonly short[] RightZone = { 8, 9, 10, 11, 12, 13, 14, 15 };

        [Fact]
        public void Certify_AcceptsTwoZonesThatFaceEachOther()
        {
            var map = FightPlacementTestMaps.Create();

            var certification = FightPlacementLayoutCertifier.Certify(map, LeftZone, RightZone);

            Assert.True(certification.IsCertified, certification.Failure);
            Assert.Equal(8, certification.BlueCount);
            Assert.Equal(8, certification.RedCount);
            Assert.Equal(1, certification.EngagementDistance);
        }

        [Fact]
        public void Certify_RejectsTooFewCellsPerTeam()
        {
            var map = FightPlacementTestMaps.Create();

            var certification = FightPlacementLayoutCertifier.Certify(map, LeftZone.Take(7), RightZone.Take(7));

            Assert.False(certification.IsCertified);
            Assert.Contains("at least 8 per team", certification.Failure);
        }

        [Fact]
        public void Certify_RejectsZonesSharingACell()
        {
            var map = FightPlacementTestMaps.Create();
            var shared = RightZone.ToArray();
            shared[0] = LeftZone[0];

            var certification = FightPlacementLayoutCertifier.Certify(map, LeftZone, shared);

            Assert.False(certification.IsCertified);
            Assert.Contains("share a cell", certification.Failure);
        }

        [Fact]
        public void Certify_RejectsAZoneRepeatingTheSameCell()
        {
            var map = FightPlacementTestMaps.Create();
            var repeated = RightZone.ToArray();
            repeated[1] = repeated[0];

            var certification = FightPlacementLayoutCertifier.Certify(map, LeftZone, repeated);

            Assert.False(certification.IsCertified);
            Assert.Contains("repeats the same cell", certification.Failure);
        }

        [Fact]
        public void Certify_RejectsAStartCellThatIsNotWalkableDuringTheFight()
        {
            var map = FightPlacementTestMaps.Create(10);

            var certification = FightPlacementLayoutCertifier.Certify(map, LeftZone, RightZone);

            Assert.False(certification.IsCertified);
            Assert.Contains("cell 10", certification.Failure);
            Assert.Contains("not walkable during a fight", certification.Failure);
        }

        [Fact]
        public void Certify_RejectsAZoneThatCannotBeReachedOnFoot()
        {
            var map = FightPlacementTestMaps.CreateOpenOnly(
                LeftZone.Concat(HighZone()).Select(id => (int)id).ToArray());

            var certification = FightPlacementLayoutCertifier.Certify(map, LeftZone, HighZone());

            Assert.False(certification.IsCertified);
            Assert.Contains("cannot be reached on foot", certification.Failure);
        }

        [Fact]
        public void Certify_RejectsZonesThatAreTooFarApartToEngage()
        {
            var map = FightPlacementTestMaps.Create();

            var certification = FightPlacementLayoutCertifier.Certify(map, LeftZone, FarZone());

            Assert.False(certification.IsCertified);
            Assert.Contains("movement cells apart", certification.Failure);
            Assert.True(certification.EngagementDistance >
                        FightPlacementLayoutCertifier.MaximumEngagementDistance);
        }

        /// <summary>Zone on the opposite corner of the grid, 21 movement cells away from the left zone.</summary>
        private static short[] HighZone()
        {
            return new short[] { 300, 301, 302, 303, 304, 305, 306, 307 };
        }

        /// <summary>Zone on the far corner of the grid, 39 movement cells away from the left zone.</summary>
        private static short[] FarZone()
        {
            return new short[] { 552, 553, 554, 555, 556, 557, 558, 559 };
        }
    }
}
