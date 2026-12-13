namespace Stump.DofusProtocol.Messages
{
    using System;
    using System.Linq;
    using System.Text;
    using Stump.DofusProtocol.Types;
    using System.Collections.Generic;
    using Stump.Core.IO;

    [Serializable]
    public class ServersListMessage : Message
    {
        // Dofus 2.73 protocol id (was 30 in 2.51); alreadyConnectedToServerId removed in 2.73
        public const uint Id = 9500;
        public override uint MessageId
        {
            get { return Id; }
        }
        public GameServerInformations[] Servers { get; set; }
        public bool CanCreateNewCharacter { get; set; }

        public ServersListMessage(GameServerInformations[] servers, bool canCreateNewCharacter)
        {
            this.Servers = servers;
            this.CanCreateNewCharacter = canCreateNewCharacter;
        }

        public ServersListMessage() { }

        public override void Serialize(IDataWriter writer)
        {
            writer.WriteShort((short)Servers.Count());
            for (var serversIndex = 0; serversIndex < Servers.Count(); serversIndex++)
            {
                var objectToSend = Servers[serversIndex];
                objectToSend.Serialize(writer);
            }
            writer.WriteBoolean(CanCreateNewCharacter);
        }

        public override void Deserialize(IDataReader reader)
        {
            var serversCount = reader.ReadUShort();
            Servers = new GameServerInformations[serversCount];
            for (var serversIndex = 0; serversIndex < serversCount; serversIndex++)
            {
                var objectToAdd = new GameServerInformations();
                objectToAdd.Deserialize(reader);
                Servers[serversIndex] = objectToAdd;
            }
            CanCreateNewCharacter = reader.ReadBoolean();
        }

    }
}
