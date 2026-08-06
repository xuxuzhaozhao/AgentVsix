using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace AgentVsix
{
    /// <summary>一条聊天记录（用户/Agent/工具调用/工具结果/系统提示/错误）。</summary>
    internal class ChatItem : INotifyPropertyChanged
    {
        private string _text;

        /// <summary>user | assistant | tool_call | tool_result | system | error</summary>
        public string Role { get; set; }

        public string Text
        {
            get => _text;
            set { _text = value; OnPropertyChanged(); }
        }

        /// <summary>回复来自哪个模型提供商（仅 assistant 角色使用），比如 "DeepSeek (deepseek-chat)"。</summary>
        private string _sourceLabel;
        public string SourceLabel
        {
            get => _sourceLabel;
            set
            {
                _sourceLabel = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(RoleLabel));
            }
        }

        /// <summary>给 UI 显示的中文角色标签，根据 Role 派生。</summary>
        public string RoleLabel
        {
            get
            {
                switch (Role)
                {
                    case "user": return "你";
                    case "assistant": return string.IsNullOrEmpty(SourceLabel) ? "Agent" : $"Agent · {SourceLabel}";
                    case "tool_call": return "🔧 调用工具";
                    case "tool_result": return "📄 工具结果";
                    case "error": return "⚠ 出错了";
                    case "system": return "系统";
                    default: return Role;
                }
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;

        private void OnPropertyChanged([CallerMemberName] string name = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
