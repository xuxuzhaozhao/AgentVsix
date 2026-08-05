using System;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.VisualStudio.Shell;
using Task = System.Threading.Tasks.Task;

namespace AgentVsix
{
    /// <summary>
    /// 插件主入口。负责注册工具窗口、命令和设置页。
    /// </summary>
    [PackageRegistration(UseManagedResourcesOnly = true, AllowsBackgroundLoading = true)]
    [InstalledProductRegistration("花都吴彦祖", "使用自定义 OpenAI 兼容 API 的 Agent 助手", "1.0")]
    [ProvideMenuResource("Menus.ctmenu", 1)]
    [ProvideToolWindow(typeof(AgentToolWindow), Style = VsDockStyle.Tabbed, Window = "DocumentWell")]
    [ProvideOptionPage(typeof(AgentOptionsPage), "花都吴彦祖", "General", 0, 0, true)]
    [Guid(PackageGuidString)]
    public sealed class AgentVsixPackage : AsyncPackage
    {
        public const string PackageGuidString = "b3b7e8b0-6b1a-4e0a-9f2a-6c1a2f6b0a11";

        protected override async Task InitializeAsync(CancellationToken cancellationToken, IProgress<ServiceProgressData> progress)
        {
            await this.JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);
            await ShowAgentWindowCommand.InitializeAsync(this);
        }

        /// <summary>
        /// 提供全局访问当前设置的入口，工具窗口和 Agent 引擎都从这里读取配置。
        /// </summary>
        public AgentOptionsPage GetOptions()
        {
            return (AgentOptionsPage)GetDialogPage(typeof(AgentOptionsPage));
        }
    }
}
