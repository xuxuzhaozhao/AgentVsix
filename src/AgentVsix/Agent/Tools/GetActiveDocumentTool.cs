using System.IO;
using System.Threading.Tasks;
using EnvDTE;
using Microsoft.VisualStudio.Shell;
using Newtonsoft.Json.Linq;

namespace AgentVsix.Agent.Tools
{
    internal class GetActiveDocumentTool : IAgentTool
    {
        public string Name => "get_active_document";
        public string Description => "获取 Visual Studio 中当前正在编辑（活动）的文件路径与完整内容，用于了解用户此刻在看什么代码。";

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

            Document doc = dte.ActiveDocument;
            if (doc == null)
            {
                return "(当前没有打开任何文档)";
            }

            string path = doc.FullName;
            string content = File.Exists(path) ? File.ReadAllText(path) : "(无法从磁盘读取，可能有未保存的更改)";
            return $"路径: {path}\n\n{content}";
        }
    }
}
