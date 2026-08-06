using Newtonsoft.Json;

namespace AgentVsix
{
    /// <summary>
    /// 一个模型提供商支持的接入方式：
    ///   ApiKey     —— 原有模式：Base URL + API Key，走 OpenAI 兼容的 /chat/completions
    ///   LoginToken —— 新模式：先用账号密码调登录接口换 token，再用 Bearer token 调自定义的
    ///                 流式聊天接口（例如内网 chatflow 服务），不支持 function calling / 工具调用
    /// </summary>
    public enum ProviderAuthMode
    {
        ApiKey = 0,
        LoginToken = 1
    }

    /// <summary>一个模型服务商的配置：自己起的名字 + 接入方式 + 对应的连接参数。</summary>
    public class ModelProvider
    {
        public string Name { get; set; } = "";

        public ProviderAuthMode AuthMode { get; set; } = ProviderAuthMode.ApiKey;

        // ===== AuthMode = ApiKey 时使用 =====
        public string BaseUrl { get; set; } = "";
        public string ApiKey { get; set; } = "";
        public string Model { get; set; } = "";

        // ===== AuthMode = LoginToken 时使用 =====
        /// <summary>登录接口地址，例如 https://xxx/api/auth/login，POST { username, password } 换 token。</summary>
        public string LoginUrl { get; set; } = "";
        /// <summary>登录成功后用 Bearer token 调用的聊天接口地址，例如 https://xxx/api/chat。</summary>
        public string ChatUrl { get; set; } = "";
        public string Username { get; set; } = "";
        public string Password { get; set; } = "";

        /// <summary>登录后缓存的 token，不落盘、不参与 JSON 持久化，仅在本次 VS 会话内存里有效。</summary>
        [JsonIgnore]
        internal string CachedToken { get; set; } = "";

        /// <summary>登录接口返回的 user_info.username，chatflow 请求体里的 config.user_id 要用到。</summary>
        [JsonIgnore]
        internal string CachedUserId { get; set; } = "";

        public override string ToString() => Name;
    }
}
