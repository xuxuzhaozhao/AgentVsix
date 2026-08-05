using System.IO;
using System.Threading.Tasks;
using AgentVsix.Agent;
using Newtonsoft.Json.Linq;

namespace AgentVsix.Agent.Tools
{
    internal class WriteFileTool : IAgentTool
    {
        private readonly ConfirmFileChangeDelegate _confirm;

        public WriteFileTool(ConfirmFileChangeDelegate confirm)
        {
            _confirm = confirm;
        }

        public string Name => "write_file";
        public string Description => "创建或整体覆盖写入解决方案目录下的某个文件。适合新建文件或大幅重写；小范围修改请优先用 search_replace_in_file。执行前会向用户展示 diff 并等待确认。";

        public JObject ParametersSchema => new JObject
        {
            ["type"] = "object",
            ["properties"] = new JObject
            {
                ["path"] = new JObject { ["type"] = "string", ["description"] = "相对于解决方案根目录的文件路径" },
                ["content"] = new JObject { ["type"] = "string", ["description"] = "要写入的完整文件内容" }
            },
            ["required"] = new JArray("path", "content")
        };

        public async Task<string> ExecuteAsync(JObject arguments)
        {
            string relativePath = (string)arguments["path"];
            string newContent = (string)arguments["content"] ?? "";
            string root = await SolutionContext.GetSolutionRootAsync();
            string fullPath = SolutionContext.ResolveSafePath(root, relativePath);

            string oldContent = File.Exists(fullPath) ? File.ReadAllText(fullPath) : "";

            bool approved = _confirm == null || await _confirm(relativePath, oldContent, newContent);
            if (!approved)
            {
                return $"[已取消] 用户拒绝了对 {relativePath} 的写入。";
            }

            Directory.CreateDirectory(Path.GetDirectoryName(fullPath));
            File.WriteAllText(fullPath, newContent);
            return $"已写入 {relativePath}（{newContent.Length} 字符）。";
        }
    }
}
