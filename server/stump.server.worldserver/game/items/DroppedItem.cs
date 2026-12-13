namespace Stump.Server.WorldServer.Game.Items
{
    public class DroppedItem
    {
        public DroppedItem(int itemId, uint amount)
        {
            ItemId = itemId;
            Amount = amount;
        }

        public int ItemId
        {
            get;
            private set;
        }

        public uint Amount
        {
            get;
            set;
        }

        public bool IgnoreGeneration
        {
            get;
            set;
        }

        /// <summary>
        /// Familier « prodige » : généré avec ses statistiques maximales (système de drop des familiers).
        /// </summary>
        public bool IsProdigy
        {
            get;
            set;
        }

        /// <summary>
        /// Nombre d'objets de cette pile qui doivent être générés avec les statistiques maximales.
        /// </summary>
        public uint ProdigyAmount
        {
            get;
            set;
        }

        public uint NormalAmount
        {
            get { return Amount > ProdigyAmount ? Amount - ProdigyAmount : 0; }
        }
    }
}
