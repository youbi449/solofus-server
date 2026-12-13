using Stump.Server.WorldServer.Game.Dialogs;

namespace Stump.Server.WorldServer.Game.Exchanges
{
    public interface IStorageCustomer
    {
        void MoveItems(bool store, System.Collections.Generic.IEnumerable<uint> guids, bool all, bool existing);

        StorageWithdrawalResult WithdrawQuantities(
            System.Collections.Generic.IReadOnlyList<StorageQuantityRequest> requests);

        /// <summary>
        /// Signal complet d'un retrait par quantites : ce qui a ete reellement
        /// deplace (peut etre un plan reduit aux pods), et ce qui a ete refuse.
        /// </summary>
        void NotifyWithdrawalOutcome(StorageWithdrawalResult result);
    }
    public abstract class Exchanger : IDialoger
    {
        private readonly IExchange m_exchange;

        protected Exchanger(IExchange exchange)
        {
            m_exchange = exchange;
        }

        public abstract bool MoveItem(uint id, int quantity);
        public abstract bool SetKamas(long amount);

        public IDialog Dialog
        {
            get { return m_exchange; }
        }
    }
}
