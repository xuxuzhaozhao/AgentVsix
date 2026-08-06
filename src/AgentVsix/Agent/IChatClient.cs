using System;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace AgentVsix.Agent
{
    /// <summary>
    /// AgentEngine 依赖的最小对话客户端抽象。目前有两种实现：
    ///   OpenAiClient   —— OpenAI 兼容 /chat/completions，支持 function calling / 工具调用
    ///   ChatflowClient —— 账号密码登录换 token 后调用自定义流式聊天接口，不支持工具调用
    /// </summary>
    internal interface IChatClient : IDisposable
    {
        /// <summary>该客户端对接的接口是否支持 function calling / 工具调用。为 false 时 AgentEngine 不会下发工具定义。</summary>
        bool SupportsTools { get; }

        /// <summary>
        /// 流式发送一轮对话请求，边收到文本增量边通过 onTextDelta 回调。
        /// 返回组装好的 assistant message JObject（包含 content 和/或 tool_calls，取决于实现是否支持工具）。
        /// cancellationToken 被取消时应尽快中断网络请求/读取，并抛出 OperationCanceledException。
        /// </summary>
        Task<JObject> ChatCompletionStreamAsync(JArray messages, JArray tools, Action<string> onTextDelta,
            CancellationToken cancellationToken = default);
    }
}

