using System;
using System.Collections.ObjectModel;
using System.Threading;
using Newtonsoft.Json.Linq;

namespace AgentVsix
{
    /// <summary>
    /// 一个独立的对话会话。每个会话有自己的对话历史（喂给模型用）和显示条目（喂给 UI 用），
    /// 互不干扰，可以同时保留多个任务的上下文，随时切换；也可以在一个会话生成回复的同时，
    /// 切到另一个会话继续操作（发消息 / 新建 / 切换提供商），互不阻塞。
    /// </summary>
    internal class ChatSession
    {
        private const string SystemPrompt =
            "你是集成在 Visual Studio 里的编程 Agent。你可以调用工具读写解决方案内的文件、" +
            "搜索代码、编译项目、查看当前打开的文档。请在动手修改代码前先用工具确认现状，" +
            "修改完成后建议调用 build_solution 验证是否编译通过。回复使用中文，简洁明了。";

        public Guid Id { get; } = Guid.NewGuid();

        /// <summary>显示在会话下拉框里的标题，默认是"新会话"，发出第一条消息后会自动改成消息摘要。</summary>
        public string Title { get; set; } = "新会话";

        /// <summary>OpenAI Chat Completions 的 messages 数组，跨轮次持续累积。</summary>
        public JArray History { get; } = new JArray();

        /// <summary>给 UI 显示用的聊天记录。</summary>
        public ObservableCollection<ChatItem> Items { get; } = new ObservableCollection<ChatItem>();

        /// <summary>这个会话里，用户是否勾选过"本次会话不再询问"，后续文件改动自动放行。</summary>
        public bool AutoApproveChanges { get; set; }

        public bool HasUserMessage { get; set; }

        /// <summary>这个会话当前是否正在等待/接收模型回复；非 null 表示正在运行，可用于取消。</summary>
        internal CancellationTokenSource RunningCts { get; set; }

        internal bool IsRunning => RunningCts != null;

        /// <summary>流式输出时，当前正在被追加文本的那一条 assistant 气泡（每个会话各自独立）。</summary>
        internal ChatItem ActiveAssistantItem { get; set; }

        public ChatSession()
        {
            History.Add(new JObject { ["role"] = "system", ["content"] = SystemPrompt });
        }

        public override string ToString() => Title;
    }
}
