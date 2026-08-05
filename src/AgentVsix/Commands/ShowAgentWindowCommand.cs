using System;
using System.ComponentModel.Design;
using Microsoft.VisualStudio.Shell;
using Task = System.Threading.Tasks.Task;

namespace AgentVsix
{
    internal sealed class ShowAgentWindowCommand
    {
        public const int CommandId = 0x0100;
        public static readonly Guid CommandSet = new Guid("c1a2b3c4-1234-4a5b-9c8d-abcdef012345");

        private readonly AsyncPackage package;

        private ShowAgentWindowCommand(AsyncPackage package, OleMenuCommandService commandService)
        {
            this.package = package ?? throw new ArgumentNullException(nameof(package));
            commandService = commandService ?? throw new ArgumentNullException(nameof(commandService));

            var menuCommandId = new CommandID(CommandSet, CommandId);
            var menuItem = new MenuCommand(this.Execute, menuCommandId);
            commandService.AddCommand(menuItem);
        }

        public static ShowAgentWindowCommand Instance { get; private set; }

        public static async Task InitializeAsync(AsyncPackage package)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(package.DisposalToken);
            OleMenuCommandService commandService = await package.GetServiceAsync(typeof(IMenuCommandService)) as OleMenuCommandService;
            Instance = new ShowAgentWindowCommand(package, commandService);
        }

        private void Execute(object sender, EventArgs e)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            this.package.JoinableTaskFactory.RunAsync(async delegate
            {
                try
                {
                    ToolWindowPane window = await this.package.ShowToolWindowAsync(
                        typeof(AgentToolWindow), 0, create: true,
                        cancellationToken: this.package.DisposalToken);

                    if (window?.Frame == null)
                    {
                        throw new NotSupportedException("无法创建 Agent 工具窗口（Frame 为空）。");
                    }
                }
                catch (Exception ex)
                {
                    await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
                    System.Windows.MessageBox.Show(
                        "打开 花都吴彦祖 窗口失败：\n\n" + ex,
                        "AgentVsix 出错了",
                        System.Windows.MessageBoxButton.OK,
                        System.Windows.MessageBoxImage.Error);
                }
            }).FileAndForget("AgentVsix/ShowAgentWindow");
        }
    }
}