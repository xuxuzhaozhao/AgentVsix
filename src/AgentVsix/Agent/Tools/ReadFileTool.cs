using System.IO;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace AgentVsix.Agent.Tools
{
    internal class ReadFileTool : IAgentTool
    {
        public string Name => "read_file";
        public string Description => "读取解决方案目录下某个文件的完整内容（相对路径）。";

        public JObject ParametersSchema => new JObject
        {
            ["type"] = "object",
            ["properties"] = new JObject
            {
                ["path"] = new JObject
                {
                    ["type"] = "string",
                    ["description"] = "相对于解决方案根目录的文件路径，例如 src/Foo/Bar.cs"
                }
            },
            ["required"] = new JArray("path")
        };

        public async Task<string> ExecuteAsync(JObject arguments)
        {
            string relativePath = (string)arguments["path"];
            string root = await SolutionContext.GetSolutionRootAsync();
            string fullPath = SolutionContext.ResolveSafePath(root, relativePath);

            if (!File.Exists(fullPath))
            {
                return $"[错误] 文件不存在: {relativePath}";
            }

            return File.ReadAllText(fullPath);
        }
    }
}
