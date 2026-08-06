using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace AgentVsix.Agent
{
    /// <summary>
    /// 面向任意 "OpenAI 兼容" Chat Completions 接口的最小客户端。
    /// 只依赖 POST {BaseUrl}/chat/completions，字段与官方 OpenAI API 保持一致，
    /// 因此对接 DeepSeek / Kimi / 智谱 / 自建服务等都应该是开箱可用的。
    /// </summary>
    internal class OpenAiClient : IChatClient
    {
        private readonly HttpClient _http;
        private readonly string _baseUrl;
        private readonly string _model;

        public bool SupportsTools => true;

        public OpenAiClient(string baseUrl, string apiKey, string model)
        {
            _baseUrl = baseUrl?.TrimEnd('/') ?? throw new ArgumentNullException(nameof(baseUrl));
            _model = model ?? throw new ArgumentNullException(nameof(model));

            _http = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
            if (!string.IsNullOrEmpty(apiKey))
            {
                _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
            }
            _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        }

        /// <summary>
        /// 发送一轮对话请求。messages 是完整历史，tools 是可选的 function 定义列表。
        /// 返回原始的 assistant message JObject（包含 content 和/或 tool_calls）。
        /// </summary>
        public async Task<JObject> ChatCompletionAsync(JArray messages, JArray tools)
        {
            var body = new JObject
            {
                ["model"] = _model,
                ["messages"] = messages,
                ["temperature"] = 0.2
            };

            if (tools != null && tools.Count > 0)
            {
                body["tools"] = tools;
                body["tool_choice"] = "auto";
            }

            string url = $"{_baseUrl}/chat/completions";
            using (var content = new StringContent(body.ToString(), Encoding.UTF8, "application/json"))
            using (var response = await _http.PostAsync(url, content))
            {
                string respText = await response.Content.ReadAsStringAsync();
                if (!response.IsSuccessStatusCode)
                {
                    throw new InvalidOperationException($"API 请求失败 ({(int)response.StatusCode} {response.ReasonPhrase}): {respText}");
                }

                JObject json;
                try
                {
                    json = JObject.Parse(respText);
                }
                catch (Exception ex)
                {
                    throw new InvalidOperationException($"无法解析接口返回的 JSON: {ex.Message}\n原始内容: {respText}");
                }

                var choices = json["choices"] as JArray;
                if (choices == null || choices.Count == 0)
                {
                    throw new InvalidOperationException($"接口返回中没有 choices 字段: {respText}");
                }

                var message = choices[0]["message"] as JObject;
                if (message == null)
                {
                    throw new InvalidOperationException($"接口返回中没有 message 字段: {respText}");
                }
                return message;
            }
        }

        /// <summary>
        /// 流式版本：以 SSE (text/event-stream) 方式请求，边收到文本增量边通过 onTextDelta 回调，
        /// 便于 UI 做打字机效果。tool_calls 的分片会在流结束后组装成完整的 JObject 一并返回。
        /// 如果目标服务其实不支持真正的流式（比如整段一次性返回、Content-Type 不是 event-stream），
        /// 会自动退化为按普通 JSON 解析一次性结果。
        /// </summary>
        public async Task<JObject> ChatCompletionStreamAsync(JArray messages, JArray tools, Action<string> onTextDelta,
            CancellationToken cancellationToken = default)
        {
            var body = new JObject
            {
                ["model"] = _model,
                ["messages"] = messages,
                ["temperature"] = 0.2,
                ["stream"] = true
            };

            if (tools != null && tools.Count > 0)
            {
                body["tools"] = tools;
                body["tool_choice"] = "auto";
            }

            string url = $"{_baseUrl}/chat/completions";
            using (var request = new HttpRequestMessage(HttpMethod.Post, url))
            {
                request.Content = new StringContent(body.ToString(), Encoding.UTF8, "application/json");
                request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));

                using (var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false))
                {
                    if (!response.IsSuccessStatusCode)
                    {
                        string errText = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                        throw new InvalidOperationException($"API 请求失败 ({(int)response.StatusCode} {response.ReasonPhrase}): {errText}");
                    }

                    var contentBuilder = new StringBuilder();
                    var rawAll = new StringBuilder();
                    var toolCallBuilders = new Dictionary<int, ToolCallBuilder>();

                    using (var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                    using (var reader = new StreamReader(stream))
                    // .NET Framework 的 StreamReader.ReadLineAsync() 不接受 CancellationToken，
                    // 取消时靠这里主动把流关掉，让阻塞中的读取尽快抛异常返回。
                    using (cancellationToken.Register(() => { try { stream.Dispose(); } catch { /* 忽略，正在取消 */ } }))
                    {
                        try
                        {
                            string line;
                            while ((line = await reader.ReadLineAsync().ConfigureAwait(false)) != null)
                            {
                                cancellationToken.ThrowIfCancellationRequested();
                                rawAll.AppendLine(line);
                                if (string.IsNullOrWhiteSpace(line) || !line.StartsWith("data:"))
                                {
                                    continue;
                                }

                                string data = line.Substring(5).Trim();
                                if (data == "[DONE]")
                                {
                                    break;
                                }

                                JObject chunk;
                                try { chunk = JObject.Parse(data); }
                                catch { continue; }

                                var delta = chunk["choices"]?[0]?["delta"] as JObject;
                                if (delta == null) continue;

                                string deltaContent = delta["content"]?.ToString();
                                if (!string.IsNullOrEmpty(deltaContent))
                                {
                                    contentBuilder.Append(deltaContent);
                                    onTextDelta?.Invoke(deltaContent);
                                }

                                var deltaToolCalls = delta["tool_calls"] as JArray;
                                if (deltaToolCalls != null)
                                {
                                    foreach (var tcToken in deltaToolCalls)
                                    {
                                        var tc = (JObject)tcToken;
                                        int index = tc["index"]?.Value<int>() ?? 0;
                                        if (!toolCallBuilders.TryGetValue(index, out var builder))
                                        {
                                            builder = new ToolCallBuilder();
                                            toolCallBuilders[index] = builder;
                                        }

                                        if (tc["id"] != null) builder.Id = (string)tc["id"];
                                        var func = tc["function"] as JObject;
                                        if (func != null)
                                        {
                                            if (func["name"] != null) builder.Name += (string)func["name"];
                                            if (func["arguments"] != null) builder.Arguments.Append((string)func["arguments"]);
                                        }
                                    }
                                }
                            }
                        }
                        catch (Exception) when (cancellationToken.IsCancellationRequested)
                        {
                            throw new OperationCanceledException(cancellationToken);
                        }
                    }

                    var message = new JObject { ["role"] = "assistant" };
                    if (contentBuilder.Length > 0)
                    {
                        message["content"] = contentBuilder.ToString();
                    }
                    if (toolCallBuilders.Count > 0)
                    {
                        var toolCallsArr = new JArray();
                        foreach (var kvp in toolCallBuilders.OrderBy(k => k.Key))
                        {
                            var b = kvp.Value;
                            toolCallsArr.Add(new JObject
                            {
                                ["id"] = b.Id,
                                ["type"] = "function",
                                ["function"] = new JObject { ["name"] = b.Name, ["arguments"] = b.Arguments.ToString() }
                            });
                        }
                        message["tool_calls"] = toolCallsArr;
                    }

                    // 兜底：如果什么都没解析到，可能对方根本没走真正的 SSE，尝试当普通 JSON 整体解析一次。
                    if (message["content"] == null && toolCallBuilders.Count == 0)
                    {
                        try
                        {
                            var whole = JObject.Parse(rawAll.ToString());
                            var choiceMsg = whole["choices"]?[0]?["message"] as JObject;
                            if (choiceMsg != null)
                            {
                                string fallbackText = choiceMsg["content"]?.ToString();
                                if (!string.IsNullOrEmpty(fallbackText))
                                {
                                    onTextDelta?.Invoke(fallbackText);
                                }
                                return choiceMsg;
                            }
                        }
                        catch
                        {
                            // 忽略，返回下面的空消息
                        }
                    }

                    return message;
                }
            }
        }

        private class ToolCallBuilder
        {
            public string Id { get; set; } = "";
            public string Name { get; set; } = "";
            public StringBuilder Arguments { get; } = new StringBuilder();
        }

        public void Dispose() => _http.Dispose();
    }
}
