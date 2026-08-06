using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AgentVsix.Agent.Tools;
using Newtonsoft.Json.Linq;

namespace AgentVsix.Agent
{
    /// <summary>
    /// 在写文件 / 局部替换前，向用户展示 diff 并等待批准。返回 true 表示批准执行。
    /// </summary>
    internal delegate Task<bool> ConfirmFileChangeDelegate(string filePath, string oldContent, string newContent);

    /// <summary>
    /// 描述执行过程中发生的一步，用于实时回显到聊天窗口。
    /// Kind: "assistant_delta"（流式文本增量）| "assistant_final"（本轮生成结束）|
    ///       "tool_call" | "tool_result" | "error"
    /// </summary>
    public class AgentStepEventArgs : EventArgs
    {
        public string Kind { get; set; }
        public string Text { get; set; }
    }

    /// <summary>
    /// Agent 核心循环：
    ///   1. 把对话历史 + 工具定义 以流式方式发给模型，边收到文本边通过 Step 事件回显
    ///   2. 如果模型要求调用工具，就执行工具（文件类工具会先弹窗确认），把结果塞回历史，回到第 1 步
    ///   3. 如果模型直接给出文本回复，结束本轮，返回给用户
    /// </summary>
    internal class AgentEngine
    {
        private readonly List<IAgentTool> _tools;
        private readonly int _maxIterations;

        public event EventHandler<AgentStepEventArgs> Step;

        public AgentEngine(AgentOptionsPage options, ConfirmFileChangeDelegate confirmChange)
        {
            _maxIterations = Math.Max(1, options.MaxToolIterations);

            _tools = new List<IAgentTool>
            {
                new ReadFileTool(),
                new WriteFileTool(confirmChange),
                new SearchReplaceTool(confirmChange),
                new ListFilesTool(),
                new SearchInFilesTool(),
                new BuildSolutionTool(),
                new GetActiveDocumentTool(),
            };

            if (options.AllowShellCommand)
            {
                _tools.Add(new RunCommandTool());
            }
        }

        private JArray BuildToolDefinitions()
        {
            var arr = new JArray();
            foreach (var tool in _tools)
            {
                arr.Add(new JObject
                {
                    ["type"] = "function",
                    ["function"] = new JObject
                    {
                        ["name"] = tool.Name,
                        ["description"] = tool.Description,
                        ["parameters"] = tool.ParametersSchema
                    }
                });
            }
            return arr;
        }

        /// <summary>
        /// 运行一整轮 Agent 任务。history 会被就地追加新的消息（assistant/tool），
        /// 调用方负责保存好这个列表以维持多轮对话上下文。
        /// </summary>
        public async Task<string> RunAsync(IChatClient client, JArray history, CancellationToken cancellationToken = default)
        {
            // chatflow 这类登录模式的客户端不支持 function calling，下发工具定义它也用不了，
            // 干脆不发；这样它就是纯聊天，不会把工具调用格式当成普通文本回复出来。
            var toolDefs = client.SupportsTools ? BuildToolDefinitions() : new JArray();

            for (int iteration = 0; iteration < _maxIterations; iteration++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                JObject assistantMessage;
                try
                {
                    assistantMessage = await client.ChatCompletionStreamAsync(history, toolDefs,
                        delta => Step?.Invoke(this, new AgentStepEventArgs { Kind = "assistant_delta", Text = delta }),
                        cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    // 用户主动点了"停止"：不当成错误提示，直接交给调用方（UI）处理。
                    throw;
                }
                catch (Exception ex)
                {
                    Step?.Invoke(this, new AgentStepEventArgs { Kind = "error", Text = ex.Message });
                    return $"[请求出错] {ex.Message}";
                }

                Step?.Invoke(this, new AgentStepEventArgs { Kind = "assistant_final", Text = "" });
                history.Add(assistantMessage);

                var toolCalls = assistantMessage["tool_calls"] as JArray;
                if (toolCalls == null || toolCalls.Count == 0)
                {
                    return assistantMessage["content"]?.ToString() ?? "";
                }

                foreach (var toolCallToken in toolCalls)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var toolCall = (JObject)toolCallToken;
                    string toolCallId = (string)toolCall["id"];
                    string funcName = (string)toolCall["function"]["name"];
                    string rawArgs = (string)toolCall["function"]["arguments"] ?? "{}";

                    Step?.Invoke(this, new AgentStepEventArgs { Kind = "tool_call", Text = FormatToolCallForDisplay(funcName, rawArgs) });

                    string resultText;
                    try
                    {
                        JObject args = JObject.Parse(string.IsNullOrWhiteSpace(rawArgs) ? "{}" : rawArgs);
                        var tool = _tools.FirstOrDefault(t => t.Name == funcName);
                        resultText = tool == null
                            ? $"[错误] 未知工具: {funcName}"
                            : await tool.ExecuteAsync(args);
                    }
                    catch (Exception ex)
                    {
                        resultText = $"[工具执行出错] {ex.Message}";
                    }

                    Step?.Invoke(this, new AgentStepEventArgs { Kind = "tool_result", Text = FormatToolResultForDisplay(funcName, resultText) });

                    history.Add(new JObject
                    {
                        ["role"] = "tool",
                        ["tool_call_id"] = toolCallId,
                        ["content"] = resultText
                    });
                }
            }

            return "[已达到最大工具调用轮数，Agent 停止。如果任务还没完成，可以让它继续。]";
        }

        /// <summary>
        /// 只影响"聊天窗口里显示什么"，不影响喂给模型的内容（那个用 resultText/rawArgs 原文，
        /// 在上面 history.Add 那里）。像 write_file 的 content 参数、read_file 的文件内容
        /// 这种可能几万字符的东西，没必要整段糊在界面上。
        /// </summary>
        private static string FormatToolCallForDisplay(string toolName, string rawArgs)
        {
            JObject args = null;
            try { args = JObject.Parse(string.IsNullOrWhiteSpace(rawArgs) ? "{}" : rawArgs); } catch { /* 忽略，走兜底 */ }

            switch (toolName)
            {
                case "read_file":
                    return $"读取文件: {(string)args?["path"] ?? "?"}";
                case "write_file":
                    return $"写入文件: {(string)args?["path"] ?? "?"}";
                case "search_replace_in_file":
                    return $"替换文件内容: {(string)args?["path"] ?? "?"}";
                case "get_active_document":
                    return "读取当前打开的文档";
                case "build_solution":
                    return "编译解决方案";
                default:
                    string display = rawArgs;
                    if (display.Length > 300)
                    {
                        display = display.Substring(0, 300) + "...(已省略)";
                    }
                    return $"{toolName}({display})";
            }
        }

        private static string FormatToolResultForDisplay(string toolName, string resultText)
        {
            if (toolName == "read_file" && !resultText.StartsWith("[错误]"))
            {
                return $"已读取（{resultText.Length} 字符），完整内容已提供给模型。";
            }
            if (toolName == "get_active_document" && !resultText.StartsWith("("))
            {
                return $"已获取当前文档内容（{resultText.Length} 字符），完整内容已提供给模型。";
            }

            const int maxDisplayChars = 800;
            if (resultText.Length > maxDisplayChars)
            {
                return resultText.Substring(0, maxDisplayChars) +
                       $"\n...(界面显示已截断，完整的 {resultText.Length} 字符已提供给模型)";
            }
            return resultText;
        }
    }
}
