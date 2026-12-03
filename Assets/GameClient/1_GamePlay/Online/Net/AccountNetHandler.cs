using System.Threading;
using System.Threading.Tasks;
using Game.Online.Protocol;

namespace Game.GamePlay.Online
{
    internal sealed class AccountNetHandler
    {
        private readonly OnlineControlProtocol _protocol;
        public AccountNetHandler(OnlineControlProtocol protocol) => _protocol = protocol;

        public Task RegisterAsync(string username, string password, CancellationToken token) =>
            _protocol.ExchangeAsync(MessageId.Register, new Credentials { Username = username, Password = password }, token);

        public async Task<OnlineRoster> LoginAsync(string username, string password, CancellationToken token)
        {
            var reply = await _protocol.ExchangeAsync(MessageId.Login,
                new Credentials { Username = username, Password = password }, token);
            return OnlineControlProtocol.ReadRoster(reply.Roster);
        }
    }
}
