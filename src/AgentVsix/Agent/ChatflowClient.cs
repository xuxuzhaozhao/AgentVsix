using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace AgentVsix.Agent
{
    /// <summary>
    /// 面向"账号密码登录换 token，再用 Bearer token 调自定义流式聊天接口"这类内网服务的客户端
    /// （对应抓包里看到的 POST /api/auth/login 换 token，再 POST /api/chat 走 SSE 流式返回）。
    ///
    /// 与 OpenAiClient 的关键区别：
    ///   - 不是 messages 数组喂全部历史，而是每次只取"当前这一条用户输入"发给后端，
    ///     由服务端自己用 session_id 维护上下文（对应截图里 Payload 的 message / session_id 字段）。
    ///   - 不支持 function calling / 工具调用，SupportsTools 恒为 false，AgentEngine 因此不会
    ///     下发工具定义，模型也就不会尝试读写文件之类的操作，纯聊天。
    ///   - token 有缓存（挂在 ModelProvider 实例上），过期或首次使用时自动登录；遇到 401 会
    ///     自动重新登录一次再重试。
    ///   - 所有网络等待都 ConfigureAwait(false)，继续执行时不会抢占 VS 的 UI 线程，
    ///     避免生成回复期间整个 IDE 卡住没法操作。
    /// </summary>
    internal class ChatflowClient : IChatClient
    {
        private readonly HttpClient _http;
        private readonly ModelProvider _provider;
        private readonly string _sessionId;

        public bool SupportsTools => false;

        /// <param name="provider">提供商配置，需要 LoginUrl / ChatUrl / Username / Password；token 缓存也挂在这个对象上。</param>
        /// <param name="sessionId">chatflow 会话 id，建议用 ChatSession.Id，保证同一个对话窗口内上下文连续。</param>
        public ChatflowClient(ModelProvider provider, string sessionId)
        {
            _provider = provider ?? throw new ArgumentNullException(nameof(provider));
            _sessionId = string.IsNullOrEmpty(sessionId) ? Guid.NewGuid().ToString() : sessionId;

            _http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
            _http.DefaultRequestHeaders.UserAgent.ParseAdd(
                "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/124.0.0.0 Safari/537.36 AgentVsix");
        }

        public async Task<JObject> ChatCompletionStreamAsync(JArray messages, JArray tools, Action<string> onTextDelta,
            CancellationToken cancellationToken = default)
        {
            // chatflow 接口不吃完整历史，只取这一轮用户刚发的内容；上下文由服务端按 session_id 维护。
            string userMessage = ExtractLastUserMessage(messages);
            if (string.IsNullOrEmpty(userMessage))
            {
                throw new InvalidOperationException("没有找到要发送的用户消息内容。");
            }

            await EnsureLoggedInAsync(false, cancellationToken).ConfigureAwait(false);

            string content;
            try
            {
                content = await SendChatRequestAsync(userMessage, onTextDelta, cancellationToken).ConfigureAwait(false);
            }
            catch (ChatflowUnauthorizedException)
            {
                // token 过期/失效：重新登录一次再试一次，避免每次都要求用户手动重连。
                await EnsureLoggedInAsync(true, cancellationToken).ConfigureAwait(false);
                content = await SendChatRequestAsync(userMessage, onTextDelta, cancellationToken).ConfigureAwait(false);
            }

            return new JObject { ["role"] = "assistant", ["content"] = content };
        }

        private static string ExtractLastUserMessage(JArray messages)
        {
            if (messages == null) return null;
            for (int i = messages.Count - 1; i >= 0; i--)
            {
                var msg = messages[i] as JObject;
                if (msg != null && (string)msg["role"] == "user")
                {
                    return msg["content"]?.ToString();
                }
            }
            return null;
        }

        // ===================== 登录 =====================

        private async Task EnsureLoggedInAsync(bool forceRelogin, CancellationToken cancellationToken)
        {
            if (!forceRelogin && !string.IsNullOrEmpty(_provider.CachedToken))
            {
                return;
            }

            if (string.IsNullOrWhiteSpace(_provider.LoginUrl))
            {
                throw new InvalidOperationException("该提供商未配置登录地址（LoginUrl）。");
            }

            var body = new JObject
            {
                ["username"] = _provider.Username ?? "",
                ["password"] = _provider.Password ?? ""
            };

            using (var requestContent = new StringContent(body.ToString(), Encoding.UTF8, "application/json"))
            using (var request = new HttpRequestMessage(HttpMethod.Post, _provider.LoginUrl) { Content = requestContent })
            {
                request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

                using (var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false))
                {
                    string respText = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    if (!response.IsSuccessStatusCode)
                    {
                        throw new InvalidOperationException($"登录失败 ({(int)response.StatusCode} {response.ReasonPhrase}): {respText}");
                    }

                    JObject json;
                    try { json = JObject.Parse(respText); }
                    catch (Exception ex)
                    {
                        throw new InvalidOperationException($"登录接口返回内容无法解析: {ex.Message}\n原始内容: {respText}");
                    }

                    bool success = json["success"]?.Value<bool>() ?? false;
                    string token = json["token"]?.ToString();
                    if (!success || string.IsNullOrEmpty(token))
                    {
                        string message = json["message"]?.ToString() ?? "未知原因";
                        throw new InvalidOperationException($"登录失败: {message}");
                    }

                    _provider.CachedToken = token;
                    _provider.CachedUserId = json["user_info"]?["username"]?.ToString() ?? _provider.Username ?? "";
                }
            }
        }

        // ===================== 聊天（SSE 流式） =====================

        private async Task<string> SendChatRequestAsync(string userMessage, Action<string> onTextDelta, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(_provider.ChatUrl))
            {
                throw new InvalidOperationException("该提供商未配置聊天接口地址（ChatUrl）。");
            }

            long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

            var body = new JObject
            {
                ["message"] = userMessage,
                ["session_id"] = _sessionId,
                ["assistant_message_id"] = (nowMs + 1).ToString(),
                ["message_id"] = nowMs.ToString(),
                ["op_type"] = 0,
                ["config"] = new JObject
                {
                    ["api_type"] = "chatflow",
                    ["user_id"] = _provider.CachedUserId,
                    ["streaming"] = true
                }
            };

            using (var requestContent = new StringContent(body.ToString(), Encoding.UTF8, "application/json"))
            using (var request = new HttpRequestMessage(HttpMethod.Post, _provider.ChatUrl) { Content = requestContent })
            {
                request.Headers.Accept.ParseAdd("*/*");
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _provider.CachedToken);

                using (var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false))
                {
                    if (response.StatusCode == HttpStatusCode.Unauthorized)
                    {
                        throw new ChatflowUnauthorizedException();
                    }
                    if (!response.IsSuccessStatusCode)
                    {
                        string errText = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                        throw new InvalidOperationException($"聊天请求失败 ({(int)response.StatusCode} {response.ReasonPhrase}): {errText}");
                    }

                    var contentBuilder = new StringBuilder();

                    using (var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                    using (var reader = new StreamReader(stream, Encoding.UTF8))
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
                                if (line.Length == 0) continue;

                                // 标准 SSE 是 "data: {...}"，同时兼容抓包里那种直接整行 JSON 的情况
                                string payload = line.StartsWith("data:") ? line.Substring(5).TrimStart() : line;
                                if (payload.Length == 0 || payload == "[DONE]") continue;

                                JObject evt;
                                try { evt = JObject.Parse(payload); }
                                catch { continue; }

                                string eventType = evt["event"]?.ToString();
                                string delta = evt["data"]?["content"]?.ToString();

                                if (eventType == "message" && !string.IsNullOrEmpty(delta))
                                {
                                    contentBuilder.Append(delta);
                                    onTextDelta?.Invoke(delta);
                                }
                            }
                        }
                        catch (Exception) when (cancellationToken.IsCancellationRequested)
                        {
                            throw new OperationCanceledException(cancellationToken);
                        }
                    }

                    return contentBuilder.ToString();
                }
            }
        }

        private class ChatflowUnauthorizedException : Exception
        {
        }

        public void Dispose() => _http.Dispose();
    }
}
