using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Game.Online.Protocol;

namespace Game.GamePlay.Online
{
    internal sealed class PlayerDataNetHandler
    {
        private readonly OnlineControlProtocol _protocol;
        public PlayerDataNetHandler(OnlineControlProtocol protocol) => _protocol = protocol;

        public async Task<OnlineRoster> ReadAsync(CancellationToken token)
        {
            var reply = await _protocol.ExchangeAsync(MessageId.GetRoster, new GetRosterRequest(), token);
            return OnlineControlProtocol.ReadRoster(reply.Roster);
        }

        public async Task<(OnlineCharacter Character, int Credits)> TrainAsync(
            long characterId, string operationId, CancellationToken token)
        {
            var reply = await _protocol.ExchangeAsync(MessageId.TrainCharacter, new TrainCharacterRequest
            {
                CharacterId = characterId,
                OperationId = operationId
            }, token);
            var receipt = reply.Training;
            if (receipt?.Character == null || receipt.OperationId != operationId ||
                receipt.Character.CharacterId != characterId)
                throw new InvalidDataException("服务器返回的培养回执与请求不匹配。");

            return (OnlineControlProtocol.ReadCharacter(receipt.Character), receipt.TrainingCredits);
        }
    }
}
