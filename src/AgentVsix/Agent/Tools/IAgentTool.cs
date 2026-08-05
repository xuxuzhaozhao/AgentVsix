using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace AgentVsix.Agent.Tools
{
    /// <summary>
    /// 一个可供大模型调用的工具。Name/Description/ParametersSchema 会被打包进
    /// OpenAI 兼容接口请求体的 "tools" 字段里，供模型做 function calling。
    /// </summary>
    public interface IAgentTool
    {
        string Name { get; }
        string Description { get; }

        /// <summary>JSON Schema，描述参数结构（OpenAI function calling 格式）。</summary>
        JObject ParametersSchema { get; }

        /// <summary>
        /// 执行工具。arguments 是模型返回的、已解析好的 JSON 参数对象。
        /// 返回值会作为字符串塞回对话历史（role=tool）里再喂给模型。
        /// </summary>
        Task<string> ExecuteAsync(JObject arguments);
    }
}
