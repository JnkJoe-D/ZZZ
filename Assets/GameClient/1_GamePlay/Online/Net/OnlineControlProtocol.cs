using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Game.Framework;
using Game.Online.Protocol;
using Google.Protobuf;

namespace Game.GamePlay.Online
{
    /// <summary>正式控制协议的请求、响应及数据转换边界。</summary>
    internal sealed class OnlineControlProtocol
    {
        private const uint Version = 1;
        private readonly TlsTcpChannel _channel;

        public OnlineControlProtocol(TlsTcpChannel channel) => _channel = channel;

        public Task HelloAsync(CancellationToken token) =>
            ExchangeAsync(MessageId.Hello, new HelloRequest { ProtocolVersion = Version }, token);

        public async Task<OnlineReply> ExchangeAsync(MessageId id, IMessage request, CancellationToken token)
        {
            var body = await _channel.RequestAsync((ushort)id, request.ToByteArray(), token);
            var reply = OnlineReply.Parser.ParseFrom(body);
            if (reply.Code == OnlineCode.VersionMismatch || reply.ProtocolVersion != Version)
                throw new OnlineRequestException("客户端与服务器协议版本不匹配。", false);
            if (reply.Code != OnlineCode.Ok)
                throw new OnlineRequestException(Message(reply.Code), reply.Code == OnlineCode.StorageUnavailable);
            return reply;
        }

        public static OnlineRoster ReadRoster(Roster data)
        {
            if (data == null || data.PlayerId <= 0 || data.ActiveCharacterId <= 0 ||
                !data.Characters.Any(c => c.CharacterId == data.ActiveCharacterId))
                throw new InvalidDataException("服务器未返回可用角色档案。");

            return new OnlineRoster(data.PlayerId, data.RealmId, data.ActiveCharacterId,
                data.TrainingCredits, data.Characters.Select(ReadCharacter).ToArray());
        }

        public static OnlineCharacter ReadCharacter(OwnedCharacter c) =>
            new OnlineCharacter(c.CharacterId, c.DefinitionId, c.Level, c.Experience);

        internal static string Message(OnlineCode code)
        {
            switch (code)
            {
                case OnlineCode.AccountUnavailable: return "这个账号名已被使用。";
                case OnlineCode.InvalidCredentials: return "账号或密码错误。";
                case OnlineCode.SessionAlreadyActive: return "账号已有活动连接。";
                case OnlineCode.Unauthenticated: return "请重新登录。";
                case OnlineCode.InsufficientTrainingCredit: return "培养额度不足。";
                case OnlineCode.CharacterNotFound: return "服务器找不到该角色。";
                case OnlineCode.OperationConflict: return "培养请求编号冲突。请刷新角色数据。";
                case OnlineCode.StorageUnavailable: return "存档服务暂时不可用，可以重试。";
                case OnlineCode.Busy: return "服务器繁忙，请稍后重试。";
                case OnlineCode.WorldModeMismatch: return "客户端与服务器的联机模式不匹配。";
                case OnlineCode.WorldActionDataMismatch: return "动作数据版本或 SHA-256 不一致，请使用同一批发布数据。";
                case OnlineCode.WorldCharacterUnsupported: return "当前角色未配置联机动作试点。";
                case OnlineCode.BadRequest: return "请求不符合服务器要求，请检查输入。";
                default: return "服务器拒绝了请求。";
            }
        }
    }

    internal sealed class OnlineRequestException : Exception
    {
        public bool OutcomeUnknown { get; }
        public OnlineRequestException(string message, bool outcomeUnknown) : base(message) =>
            OutcomeUnknown = outcomeUnknown;
    }
}
