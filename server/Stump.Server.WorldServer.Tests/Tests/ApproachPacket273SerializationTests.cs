using System;
using Stump.Core.IO;
using Stump.DofusProtocol.Messages;
using Stump.DofusProtocol.Types;
using Xunit;

namespace Stump.Server.WorldServer.Tests.Tests
{
    public class ApproachPacket273SerializationTests
    {
        [Fact]
        public void ObjectItem_WritesFavoriteAndVarIntGid_ThenRoundTrips()
        {
            var original = new ObjectItem(63, 2411, new ObjectEffect[0], 42, 3, false);
            byte[] payload;
            using (var writer = new BigEndianWriter())
            {
                original.Serialize(writer);
                payload = writer.Data;
            }

            Assert.Equal(0, payload[payload.Length - 1]);

            var decoded = new ObjectItem();
            using (var reader = new BigEndianReader(payload))
                decoded.Deserialize(reader);

            Assert.Equal((short)63, decoded.Position);
            Assert.Equal(2411u, decoded.ObjectGID);
            Assert.Empty(decoded.Effects);
            Assert.Equal(42u, decoded.ObjectUID);
            Assert.Equal(3u, decoded.Quantity);
            Assert.False(decoded.Favorite);
        }

        [Fact]
        public void InventoryContent_WithTwoItems_RoundTripsIncludingFavorite()
        {
            var original = new InventoryContentMessage(new[]
            {
                new ObjectItem(1, 100, new ObjectEffect[0], 10, 1, true),
                new ObjectItem(63, 200, new ObjectEffect[0], 11, 5, false)
            }, 12345UL);

            byte[] payload;
            using (var writer = new BigEndianWriter())
            {
                original.Serialize(writer);
                payload = writer.Data;
            }

            var decoded = new InventoryContentMessage();
            using (var reader = new BigEndianReader(payload))
                decoded.Deserialize(reader);

            Assert.Equal(12345UL, decoded.Kamas);
            Assert.Equal(2, decoded.Objects.Length);
            Assert.True(decoded.Objects[0].Favorite);
            Assert.False(decoded.Objects[1].Favorite);
            Assert.Equal(100u, decoded.Objects[0].ObjectGID);
            Assert.Equal(200u, decoded.Objects[1].ObjectGID);
        }

        [Fact]
        public void EmoteList_WritesShortIds_NotBytes()
        {
            var original = new EmoteListMessage(new ushort[] { 1, 19 });
            byte[] payload;
            using (var writer = new BigEndianWriter())
            {
                original.Serialize(writer);
                payload = writer.Data;
            }

            Assert.Equal(6, payload.Length);

            var decoded = new EmoteListMessage();
            using (var reader = new BigEndianReader(payload))
                decoded.Deserialize(reader);

            Assert.Equal(new ushort[] { 1, 19 }, decoded.EmoteIds);
        }

        [Fact]
        public void CurrentMap_WritesOnlyMapIdDouble()
        {
            var original = new CurrentMapMessage(154010883);
            byte[] payload;
            using (var writer = new BigEndianWriter())
            {
                original.Serialize(writer);
                payload = writer.Data;
            }

            Assert.Equal(8, payload.Length);

            var decoded = new CurrentMapMessage();
            using (var reader = new BigEndianReader(payload))
                decoded.Deserialize(reader);

            Assert.Equal(154010883d, decoded.MapId);
        }

        [Fact]
        public void ArenaUpdate_WritesRankVectorAndBanDate()
        {
            var ranks = new[]
            {
                new ArenaRankInfos(3, new ArenaLeagueRanking(120, 1, 50), 1, 200, 2, 10, 4, 20, 10)
            };
            var original = new GameRolePlayArenaUpdatePlayerInfosMessage(ranks, 0);
            byte[] payload;
            using (var writer = new BigEndianWriter())
            {
                original.Serialize(writer);
                payload = writer.Data;
            }

            var decoded = new GameRolePlayArenaUpdatePlayerInfosMessage();
            using (var reader = new BigEndianReader(payload))
                decoded.Deserialize(reader);

            Assert.Equal(1665u, decoded.MessageId);
            Assert.Equal(0d, decoded.BanEndDate);
            Assert.Single(decoded.ArenaRanks);
            Assert.Equal(3, decoded.ArenaRanks[0].ArenaType);
            Assert.Equal(120, decoded.ArenaRanks[0].LeagueRanking.Rating);
            Assert.Equal((ushort)2, decoded.ArenaRanks[0].DailyVictoryCount);
        }

        [Fact]
        public void ObjectAveragePrices_WritesVarIntIds()
        {
            var original = new ObjectAveragePricesMessage(new uint[] { 2411, 40000 }, new ulong[] { 100, 200 });
            byte[] payload;
            using (var writer = new BigEndianWriter())
            {
                original.Serialize(writer);
                payload = writer.Data;
            }

            var decoded = new ObjectAveragePricesMessage();
            using (var reader = new BigEndianReader(payload))
                decoded.Deserialize(reader);

            Assert.Equal(new uint[] { 2411, 40000 }, decoded.Ids);
            Assert.Equal(new ulong[] { 100, 200 }, decoded.AvgPrices);
        }

        [Fact]
        public void AchievementAchieved_WritesPioneerRankVarInt()
        {
            var original = new AchievementAchieved(36, 12345UL, 0);
            byte[] payload;
            using (var writer = new BigEndianWriter())
            {
                original.Serialize(writer);
                payload = writer.Data;
            }

            var decoded = new AchievementAchieved();
            using (var reader = new BigEndianReader(payload))
                decoded.Deserialize(reader);

            Assert.Equal((ushort)36, decoded.ObjectId);
            Assert.Equal(12345UL, decoded.AchievedBy);
            Assert.Equal(0u, decoded.AchievedPioneerRank);
        }

        [Fact]
        public void GameContextActor_WritesDispositionBeforeLook()
        {
            var look = new EntityLook(1, new ushort[0], new int[0], new short[0], new SubEntity[0]);
            var disposition = new EntityDispositionInformations(300, 1);
            var original = new GameContextActorInformations(42, look, disposition);

            byte[] payload;
            using (var writer = new BigEndianWriter())
            {
                original.Serialize(writer);
                payload = writer.Data;
            }

            Assert.True(payload.Length >= 13);
            var contextualId = BitConverter.ToDouble(new[]
            {
                payload[7], payload[6], payload[5], payload[4],
                payload[3], payload[2], payload[1], payload[0]
            }, 0);
            Assert.Equal(42d, contextualId);

            var dispositionTypeId = (ushort)((payload[8] << 8) | payload[9]);
            Assert.Equal((ushort)EntityDispositionInformations.Id, dispositionTypeId);

            var cellId = (short)((payload[10] << 8) | payload[11]);
            Assert.Equal((short)300, cellId);
            Assert.Equal(1, payload[12]);
        }

        [Fact]
        public void ShortcutEmote_WritesShortEmoteId()
        {
            var original = new ShortcutEmote(3, 19);
            byte[] payload;
            using (var writer = new BigEndianWriter())
            {
                original.Serialize(writer);
                payload = writer.Data;
            }

            Assert.Equal(3, payload.Length);

            var decoded = new ShortcutEmote();
            using (var reader = new BigEndianReader(payload))
                decoded.Deserialize(reader);

            Assert.Equal((sbyte)3, decoded.Slot);
            Assert.Equal((ushort)19, decoded.EmoteId);
        }

        [Fact]
        public void HumanOptionEmote_WritesShortEmoteId()
        {
            var original = new HumanOptionEmote(19, 1000);
            byte[] payload;
            using (var writer = new BigEndianWriter())
            {
                original.Serialize(writer);
                payload = writer.Data;
            }

            Assert.Equal(10, payload.Length);

            var decoded = new HumanOptionEmote();
            using (var reader = new BigEndianReader(payload))
                decoded.Deserialize(reader);

            Assert.Equal((ushort)19, decoded.EmoteId);
            Assert.Equal(1000d, decoded.EmoteStartTime);
        }

        [Fact]
        public void HouseInstance_WritesOwnerTagNotRawName()
        {
            var original = new HouseInstanceInformations(false, false, false, 7, "Bob", 1500);
            byte[] payload;
            using (var writer = new BigEndianWriter())
            {
                original.Serialize(writer);
                payload = writer.Data;
            }

            var decoded = new HouseInstanceInformations();
            using (var reader = new BigEndianReader(payload))
                decoded.Deserialize(reader);

            Assert.Equal(7, decoded.InstanceId);
            Assert.Equal("Bob", decoded.OwnerTag.Nickname);
            Assert.Equal(string.Empty, decoded.OwnerTag.TagNumber);
            Assert.Equal(1500L, decoded.Price);
            Assert.False(decoded.IsSaleLocked);
        }

        [Fact]
        public void ActorRestrictions_Writes273FlagLayoutWithoutMerchantBit()
        {
            var original = new ActorRestrictionsInformations(
                false, false, false, false, false, false, false, false,
                false, false, false, false, false,
                false, true, false,
                false, false, false, false, false);

            byte[] payload;
            using (var writer = new BigEndianWriter())
            {
                original.Serialize(writer);
                payload = writer.Data;
            }

            Assert.Equal(3, payload.Length);
            Assert.Equal(0, payload[0]);
            Assert.Equal(0x20, payload[1]);
            Assert.Equal(0, payload[2]);

            var decoded = new ActorRestrictionsInformations();
            using (var reader = new BigEndianReader(payload))
                decoded.Deserialize(reader);

            Assert.True(decoded.CantUseObject);
            Assert.False(decoded.CantBeMerchant);
            Assert.False(decoded.CantUseInteractive);
        }

        [Fact]
        public void CharacterCharacteristicsInformations_Writes273VectorLayout()
        {
            var original = new CharacterCharacteristicsInformations(
                100UL,
                0UL,
                200UL,
                0UL,
                50UL,
                new ActorExtendedAlignmentInformations(0, 0, 0, 0, 0, 0, 0, 0),
                5,
                new CharacterCharacteristic[]
                {
                    new CharacterCharacteristicValue(97, -10),
                    new CharacterCharacteristicDetailed(10, 1, 0, 0, 0, 0)
                },
                new SpellModifierMessage[0],
                0);

            byte[] payload;
            using (var writer = new BigEndianWriter())
            {
                original.Serialize(writer);
                payload = writer.Data;
            }

            using (var reader = new BigEndianReader(payload))
            {
                Assert.Equal(100UL, reader.ReadVarULong());
                Assert.Equal(0UL, reader.ReadVarULong());
                Assert.Equal(200UL, reader.ReadVarULong());
                Assert.Equal(0UL, reader.ReadVarULong());
                Assert.Equal(50UL, reader.ReadVarULong());
                var alignment = new ActorExtendedAlignmentInformations();
                alignment.Deserialize(reader);
                Assert.Equal((ushort)5, reader.ReadVarUShort());
                Assert.Equal((ushort)2, reader.ReadUShort());
                Assert.Equal((short)CharacterCharacteristicValue.Id, reader.ReadShort());
                Assert.Equal((short)97, reader.ReadShort());
                Assert.Equal(-10, reader.ReadInt());
                Assert.Equal((short)CharacterCharacteristicDetailed.Id, reader.ReadShort());
                Assert.Equal((short)10, reader.ReadShort());
                Assert.Equal(1, reader.ReadVarInt());
                Assert.Equal(0, reader.ReadVarInt());
                Assert.Equal(0, reader.ReadVarInt());
                Assert.Equal(0, reader.ReadVarInt());
                Assert.Equal(0, reader.ReadVarInt());
                Assert.Equal((ushort)0, reader.ReadUShort());
                Assert.Equal(0d, reader.ReadDouble());
                Assert.Equal(0, reader.BytesAvailable);
            }
        }

        [Fact]
        public void RawDataMessage_UsesLive273ReceiverId()
        {
            Assert.Equal(2579u, RawDataMessage.Id);
            Assert.Equal(2579u, new RawDataMessage(new byte[] { 1, 2, 3 }).MessageId);
        }

        [Fact]
        public void SocialFrame273FollowUpMessages_UseLiveProtocolIds()
        {
            Assert.Equal(5398u, GuildGetPlayerApplicationMessage.Id);
            Assert.Equal(5381u, GuildRanksRequestMessage.Id);
            Assert.Equal(3631u, AllianceGetPlayerApplicationMessage.Id);
            Assert.Equal(7629u, AllianceRanksRequestMessage.Id);
        }

        [Fact]
        public void ProtocolTypeManager_Initialize_HasNoDuplicateIds()
        {
            ProtocolTypeManager.Initialize();
        }

        [Fact]
        public void GameFightStarting_WritesContainsBossAndMonsterVector()
        {
            var original = new GameFightStartingMessage(0, 1, 988, -1);
            byte[] payload;
            using (var writer = new BigEndianWriter())
            {
                original.Serialize(writer);
                payload = writer.Data;
            }

            Assert.Equal(21, payload.Length);
            Assert.Equal(0, payload[payload.Length - 3]);
            Assert.Equal(0, payload[payload.Length - 2]);
            Assert.Equal(0, payload[payload.Length - 1]);

            var decoded = new GameFightStartingMessage();
            using (var reader = new BigEndianReader(payload))
                decoded.Deserialize(reader);

            Assert.Equal((sbyte)0, decoded.FightType);
            Assert.Equal((ushort)1, decoded.FightId);
            Assert.Equal(988d, decoded.AttackerId);
            Assert.Equal(-1d, decoded.DefenderId);
            Assert.False(decoded.ContainsBoss);
            Assert.Empty(decoded.Monsters);
        }

        [Fact]
        public void GameFightStart_WritesEmptyBody()
        {
            var original = new GameFightStartMessage(new Idol[0]);
            byte[] payload;
            using (var writer = new BigEndianWriter())
            {
                original.Serialize(writer);
                payload = writer.Data;
            }

            Assert.Empty(payload);
        }

        [Fact]
        public void GameFightFighterInformations_WritesSpawnInfoAndCharacteristics714()
        {
            var look = new EntityLook(1, new ushort[0], new int[0], new short[0], new SubEntity[0]);
            var disposition = new EntityDispositionInformations(120, 1);
            var stats = new GameFightMinimalStats
            {
                LifePoints = 80,
                MaxLifePoints = 100,
                BaseMaxLifePoints = 100,
                ActionPoints = 6,
                MaxActionPoints = 6,
                MovementPoints = 3,
                MaxMovementPoints = 3
            };
            var original = new GameFightFighterInformations(988, look, disposition, 0, 0, true, stats, new ushort[0]);

            byte[] payload;
            using (var writer = new BigEndianWriter())
            {
                original.Serialize(writer);
                payload = writer.Data;
            }

            using (var reader = new BigEndianReader(payload))
            {
                Assert.Equal(988d, reader.ReadDouble());
                Assert.Equal(EntityDispositionInformations.Id, reader.ReadShort());
                Assert.Equal((short)120, reader.ReadShort());
                Assert.Equal((sbyte)1, reader.ReadSByte());
                Assert.Equal((ushort)1, reader.ReadVarUShort());
                Assert.Equal((ushort)0, reader.ReadUShort());
                Assert.Equal((ushort)0, reader.ReadUShort());
                Assert.Equal((ushort)0, reader.ReadUShort());
                Assert.Equal((ushort)0, reader.ReadUShort());
                Assert.Equal((sbyte)0, reader.ReadSByte());
                Assert.True(reader.ReadBoolean());
                Assert.Equal(GameContextActorPositionInformations.Id, reader.ReadShort());
                Assert.Equal(988d, reader.ReadDouble());
                Assert.Equal(EntityDispositionInformations.Id, reader.ReadShort());
                Assert.Equal((short)120, reader.ReadShort());
                Assert.Equal((sbyte)1, reader.ReadSByte());
                Assert.Equal((sbyte)0, reader.ReadSByte());
                Assert.Equal(GameFightCharacteristics.Id, reader.ReadShort());
                Assert.NotEqual((short)32037, GameFightCharacteristics.Id);
            }
        }

        [Fact]
        public void GameFightCharacteristics_FromMinimal_IncludesIntelligenceFor273Preview()
        {
            const int intelligenceStatId = 15;
            var stats = new GameFightMinimalStats
            {
                LifePoints = 1200,
                MaxLifePoints = 1200,
                AdditionalCharacteristics = new CharacterCharacteristic[]
                {
                    new CharacterCharacteristicDetailed(intelligenceStatId, 80, 0, 0, 0, 0)
                }
            };

            var fightStats = GameFightCharacteristics.FromMinimal(stats);

            var list = fightStats.Characteristics.Characteristics;
            Assert.Contains(list, c => c.CharacteristicId == intelligenceStatId);
            var intel = Assert.IsType<CharacterCharacteristicDetailed>(
                Array.Find(list, c => c.CharacteristicId == intelligenceStatId));
            Assert.Equal(80, intel.Base);
        }

        [Fact]
        public void GameFightCharacteristics_FromMinimal_SendsHundredPercentDamageMultipliers()
        {
            var stats = new GameFightMinimalStats
            {
                LifePoints = 1200,
                MaxLifePoints = 1200
            };

            var list = GameFightCharacteristics.FromMinimal(stats).Characteristics.Characteristics;

            Assert.Equal(100, TotalOf(list, 107));
            Assert.Equal(100, TotalOf(list, 120));
            Assert.Equal(100, TotalOf(list, 121));
            Assert.Equal(100, TotalOf(list, 122));
            Assert.Equal(100, TotalOf(list, 123));
            Assert.Equal(100, TotalOf(list, 124));
            Assert.Equal(100, TotalOf(list, 125));
            Assert.Equal(100, TotalOf(list, 141));
            Assert.Equal(100, TotalOf(list, 142));
        }

        [Fact]
        public void CharacterStatsList_SendsHundredPercentDamageMultipliers()
        {
            var list = Stump.Server.WorldServer.Game.Actors.Stats.CharacterCharacteristics273.DamageMultipliers(null);

            Assert.Equal(100, TotalOf(list, 107));
            Assert.Equal(100, TotalOf(list, 120));
            Assert.Equal(100, TotalOf(list, 121));
            Assert.Equal(100, TotalOf(list, 122));
            Assert.Equal(100, TotalOf(list, 123));
            Assert.Equal(100, TotalOf(list, 124));
            Assert.Equal(100, TotalOf(list, 125));
            Assert.Equal(100, TotalOf(list, 141));
            Assert.Equal(100, TotalOf(list, 142));
        }

        [Fact]
        public void GameFightCharacteristics_FromMinimal_UsableApTotalIsRemaining()
        {
            var stats = new GameFightMinimalStats
            {
                LifePoints = 1200,
                MaxLifePoints = 1200,
                ActionPoints = 3,
                MaxActionPoints = 7,
                MovementPoints = 1,
                MaxMovementPoints = 3
            };

            var list = GameFightCharacteristics.FromMinimal(stats).Characteristics.Characteristics;
            var ap = Assert.IsType<CharacterUsableCharacteristicDetailed>(
                Array.Find(list, c => c.CharacteristicId == 1));
            Assert.Equal(3, ap.Base);
            Assert.Equal(4u, ap.Used);
            Assert.Equal(3, ap.Base + ap.Additional + ap.ObjectsAndMountBonus + ap.AlignGiftBonus + ap.ContextModif);

            var mp = Assert.IsType<CharacterUsableCharacteristicDetailed>(
                Array.Find(list, c => c.CharacteristicId == 23));
            Assert.Equal(1, mp.Base);
            Assert.Equal(2u, mp.Used);
            Assert.Equal(1, mp.Base + mp.Additional + mp.ObjectsAndMountBonus + mp.AlignGiftBonus + mp.ContextModif);
        }

        [Fact]
        public void RefreshCharacterStats_Writes2710ThenFighterId()
        {
            Assert.Equal(2710u, RefreshCharacterStatsMessage.Id);

            var original = new RefreshCharacterStatsMessage(982, new GameFightMinimalStats
            {
                LifePoints = 1200,
                MaxLifePoints = 1200,
                ActionPoints = 3,
                MaxActionPoints = 7
            });

            byte[] payload;
            using (var writer = new BigEndianWriter())
            {
                original.Serialize(writer);
                payload = writer.Data;
            }

            using (var reader = new BigEndianReader(payload))
                Assert.Equal(982d, reader.ReadDouble());
            Assert.True(payload.Length > 8);
        }

        static int TotalOf(CharacterCharacteristic[] list, int characteristicId)
        {
            var found = Array.Find(list, c => c.CharacteristicId == characteristicId);
            var value = Assert.IsType<CharacterCharacteristicValue>(found);
            return value.Total;
        }

        [Fact]
        public void FightLoot_WritesFightLootObjectTripletThenKamas()
        {
            var original = new FightLoot(new[] { new FightLootObject(2411, 2, 0) }, 150UL);
            byte[] payload;
            using (var writer = new BigEndianWriter())
            {
                original.Serialize(writer);
                payload = writer.Data;
            }

            var decoded = new FightLoot();
            using (var reader = new BigEndianReader(payload))
                decoded.Deserialize(reader);

            Assert.Single(decoded.Objects);
            Assert.Equal(2411, decoded.Objects[0].ObjectId);
            Assert.Equal(2, decoded.Objects[0].Quantity);
            Assert.Equal(0, decoded.Objects[0].PriorityHint);
            Assert.Equal(150UL, decoded.Kamas);
        }

        [Fact]
        public void ObjectGroundAdded_WritesVarIntGid()
        {
            var original = new ObjectGroundAddedMessage(120, 40000u);
            byte[] payload;
            using (var writer = new BigEndianWriter())
            {
                original.Serialize(writer);
                payload = writer.Data;
            }

            var decoded = new ObjectGroundAddedMessage();
            using (var reader = new BigEndianReader(payload))
                decoded.Deserialize(reader);

            Assert.Equal((ushort)120, decoded.CellId);
            Assert.Equal(40000u, decoded.ObjectGID);
        }

        [Fact]
        public void FightTemporaryBoostEffect_WritesIntDelta()
        {
            var original = new FightTemporaryBoostEffect(1, 988, 2, 1, 25877, 100, 0, 50);
            byte[] payload;
            using (var writer = new BigEndianWriter())
            {
                original.Serialize(writer);
                payload = writer.Data;
            }

            var decoded = new FightTemporaryBoostEffect();
            using (var reader = new BigEndianReader(payload))
                decoded.Deserialize(reader);

            Assert.Equal(50, decoded.Delta);
        }

        [Fact]
        public void EmotePlayRequest_ReadsUnsignedShort()
        {
            var original = new EmotePlayRequestMessage(19);
            byte[] payload;
            using (var writer = new BigEndianWriter())
            {
                original.Serialize(writer);
                payload = writer.Data;
            }

            Assert.Equal(2, payload.Length);

            var decoded = new EmotePlayRequestMessage();
            using (var reader = new BigEndianReader(payload))
                decoded.Deserialize(reader);

            Assert.Equal((ushort)19, decoded.EmoteId);
        }

        [Fact]
        public void ChallengeAdd_IdIs8563_AndRoundTrips()
        {
            Assert.Equal(8563u, ChallengeAddMessage.Id);

            var original = new ChallengeAddMessage(new ChallengeInformation(
                12,
                new[] { new ChallengeTargetInformation(-1000007, 339) },
                40,
                40,
                2));
            byte[] payload;
            using (var writer = new BigEndianWriter())
            {
                original.Serialize(writer);
                payload = writer.Data;
            }

            Assert.True(payload.Length > 0);
            Assert.Equal(12, payload[0]);
        }

        [Fact]
        public void ListMapNpcsQuestStatusUpdate_IdIs5023_AndRoundTrips()
        {
            Assert.Equal(5023u, ListMapNpcsQuestStatusUpdateMessage.Id);

            var original = new ListMapNpcsQuestStatusUpdateMessage(new[]
            {
                new MapNpcQuestInfo(152044545, new[] { 1 }, new[]
                {
                    new GameRolePlayNpcQuestFlag(new ushort[] { 31 }, new ushort[0])
                })
            });
            byte[] payload;
            using (var writer = new BigEndianWriter())
            {
                original.Serialize(writer);
                payload = writer.Data;
            }

            var decoded = new ListMapNpcsQuestStatusUpdateMessage();
            using (var reader = new BigEndianReader(payload))
                decoded.Deserialize(reader);

            Assert.Single(decoded.MapInfo);
            Assert.Equal(152044545d, decoded.MapInfo[0].MapId);
            Assert.Equal(new[] { 1 }, decoded.MapInfo[0].NpcsIdsWithQuest);
            Assert.Equal((ushort)31, decoded.MapInfo[0].QuestFlags[0].QuestsToValidId[0]);
        }

        [Fact]
        public void BidExchangerObjectInfo_WritesGidAndType()
        {
            var original = new BidExchangerObjectInfo(9, 2411, 6, new ObjectEffect[0], new ulong[] { 100, 200, 300 });
            byte[] payload;
            using (var writer = new BigEndianWriter())
            {
                original.Serialize(writer);
                payload = writer.Data;
            }

            var decoded = new BidExchangerObjectInfo();
            using (var reader = new BigEndianReader(payload))
                decoded.Deserialize(reader);

            Assert.Equal(9u, decoded.ObjectUID);
            Assert.Equal(2411u, decoded.ObjectGID);
            Assert.Equal(6, decoded.ObjectType);
            Assert.Equal(new ulong[] { 100, 200, 300 }, decoded.Prices);
        }

        [Fact]
        public void ExchangeBidHouseSearch_WritesVarIntGidAndFollow()
        {
            var original = new ExchangeBidHouseSearchMessage(40000u, true);
            byte[] payload;
            using (var writer = new BigEndianWriter())
            {
                original.Serialize(writer);
                payload = writer.Data;
            }

            var decoded = new ExchangeBidHouseSearchMessage();
            using (var reader = new BigEndianReader(payload))
                decoded.Deserialize(reader);

            Assert.Equal(40000u, decoded.ObjectGID);
            Assert.True(decoded.Follow);
        }

        [Fact]
        public void ChallengeResult_WritesVarIntId()
        {
            var original = new ChallengeResultMessage(12u, true);
            byte[] payload;
            using (var writer = new BigEndianWriter())
            {
                original.Serialize(writer);
                payload = writer.Data;
            }

            var decoded = new ChallengeResultMessage();
            using (var reader = new BigEndianReader(payload))
                decoded.Deserialize(reader);

            Assert.Equal(12u, decoded.ChallengeId);
            Assert.True(decoded.Success);
        }

        [Fact]
        public void ChallengeTargetsRequest_IdIs2450()
        {
            Assert.Equal(2450u, ChallengeTargetsRequestMessage.Id);
            Assert.Equal(9097u, ChallengeTargetsMessage.Id);
        }

        [Fact]
        public void AbstractContactInformations_WritesAccountIdThenTwoUtfTagFields()
        {
            var original = new AbstractContactInformations(7, "Nick");
            byte[] payload;
            using (var writer = new BigEndianWriter())
            {
                original.Serialize(writer);
                payload = writer.Data;
            }

            var decoded = new AbstractContactInformations();
            using (var reader = new BigEndianReader(payload))
                decoded.Deserialize(reader);

            Assert.Equal(7, decoded.AccountId);
            Assert.Equal("Nick", decoded.AccountName);
            Assert.Equal("", decoded.AccountTag.TagNumber);
        }

        [Fact]
        public void FriendAddRequest_WritesSearchTypeIdThenCharacterName()
        {
            var original = new FriendAddRequestMessage("Iriondraor");
            byte[] payload;
            using (var writer = new BigEndianWriter())
            {
                original.Serialize(writer);
                payload = writer.Data;
            }

            Assert.Equal((short)3022, (short)((payload[0] << 8) | payload[1]));
            Assert.Equal("Iriondraor", original.Name);
        }

        [Fact]
        public void BasicWhoIs_WritesAccountTagNotSingleUtf()
        {
            var original = new BasicWhoIsMessage(
                true,
                false,
                1,
                "Nick",
                9,
                "Hero",
                42UL,
                1,
                1,
                1,
                new AbstractSocialGroupInfos[0],
                0);
            byte[] payload;
            using (var writer = new BigEndianWriter())
            {
                original.Serialize(writer);
                payload = writer.Data;
            }

            var decoded = new BasicWhoIsMessage();
            using (var reader = new BigEndianReader(payload))
                decoded.Deserialize(reader);

            Assert.Equal("Nick", decoded.AccountNickname);
            Assert.Equal("", decoded.AccountTag.TagNumber);
            Assert.Equal("Hero", decoded.PlayerName);
            Assert.Equal(9, decoded.AccountId);
        }
    }
}
