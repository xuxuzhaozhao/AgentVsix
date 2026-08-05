namespace AgentVsix
{
    /// <summary>一个模型服务商的配置：自己起的名字 + Base URL + API Key + 模型 ID。</summary>
    public class ModelProvider
    {
        public string Name { get; set; } = "";
        public string BaseUrl { get; set; } = "";
        public string ApiKey { get; set; } = "";
        public string Model { get; set; } = "";

        public override string ToString() => Name;
    }
}
