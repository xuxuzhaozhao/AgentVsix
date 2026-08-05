using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using Microsoft.VisualStudio.Shell;
using Newtonsoft.Json;

namespace AgentVsix
{
    /// <summary>
    /// 出现在 工具 -> 选项 -> 花都吴彦祖 里的设置页。
    /// 模型提供商列表现在通过工具窗口自己的 UI 管理（增删改都在聊天面板里），
    /// 这里只保留跟"Agent 怎么干活"相关的全局行为开关。
    /// ProvidersJson / SelectedProviderName 仍然存在这个设置页里做持久化，
    /// 只是标了 Browsable(false)，不在 VS 的选项对话框里露出来，避免用户手改 JSON 改坏了。
    /// </summary>
    public class AgentOptionsPage : DialogPage
    {
        [Browsable(false)]
        public string ProvidersJson { get; set; } = "[]";

        [Browsable(false)]
        public string SelectedProviderName { get; set; } = "";

        [Browsable(false)]
        public bool DarkTheme { get; set; } = false;

        [Category("Agent 行为")]
        [DisplayName("最大工具调用轮数")]
        [Description("防止死循环：Agent 一次任务里最多执行多少轮工具调用。")]
        public int MaxToolIterations { get; set; } = 12;

        [Category("Agent 行为")]
        [DisplayName("允许执行 Shell 命令")]
        [Description("是否允许 Agent 使用 run_command 工具直接执行系统命令（例如 dotnet test）。关闭后该工具不可用，更安全。")]
        public bool AllowShellCommand { get; set; } = false;

        public List<ModelProvider> GetProviders()
        {
            try
            {
                return JsonConvert.DeserializeObject<List<ModelProvider>>(ProvidersJson) ?? new List<ModelProvider>();
            }
            catch
            {
                return new List<ModelProvider>();
            }
        }

        public void SetProviders(IEnumerable<ModelProvider> providers)
        {
            ProvidersJson = JsonConvert.SerializeObject(providers?.ToList() ?? new List<ModelProvider>());
        }
    }
}
