using System.Text;
using System.Threading.Tasks;
using EnvDTE;
using EnvDTE80;
using Microsoft.VisualStudio.Shell;
using Newtonsoft.Json.Linq;

namespace AgentVsix.Agent.Tools
{
    internal class BuildSolutionTool : IAgentTool
    {
        public string Name => "build_solution";
        public string Description => "编译当前打开的解决方案（等同于按 Ctrl+Shift+B），返回是否成功以及错误/警告列表，供你据此继续修复代码。";

        public JObject ParametersSchema => new JObject
        {
            ["type"] = "object",
            ["properties"] = new JObject(),
            ["required"] = new JArray()
        };

        public async Task<string> ExecuteAsync(JObject arguments)
        {
            var dte = await SolutionContext.GetDteAsync();
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();

            var solutionBuild = dte.Solution.SolutionBuild;
            solutionBuild.Build(WaitForBuildToFinish: true);

            var sb = new StringBuilder();
            int errorCount = 0, warningCount = 0;

            var errorList = dte.ToolWindows.ErrorList;
            if (errorList?.ErrorItems != null)
            {
                var items = errorList.ErrorItems;
                int total = items.Count;
                for (int i = 1; i <= total; i++)
                {
                    var item = items.Item(i);
                    string kind = item.ErrorLevel == vsBuildErrorLevel.vsBuildErrorLevelHigh ? "错误" : "警告";
                    if (kind == "错误") errorCount++; else warningCount++;
                    sb.AppendLine($"[{kind}] {item.FileName}({item.Line},{item.Column}): {item.Description}");
                }
            }

            bool lastBuildOk = solutionBuild.LastBuildInfo == 0;
            string header = lastBuildOk
                ? $"编译成功。({warningCount} 个警告)"
                : $"编译失败，共 {errorCount} 个错误、{warningCount} 个警告：";

            return sb.Length > 0 ? header + "\n" + sb.ToString() : header;
        }
    }
}
