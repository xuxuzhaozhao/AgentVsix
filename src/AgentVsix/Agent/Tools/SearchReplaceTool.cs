using System.IO;
using System.Threading.Tasks;
using AgentVsix.Agent;
using Newtonsoft.Json.Linq;

namespace AgentVsix.Agent.Tools
{
    internal class SearchReplaceTool : IAgentTool
    {
        private readonly ConfirmFileChangeDelegate _confirm;

        public SearchReplaceTool(ConfirmFileChangeDelegate confirm)
        {
            _confirm = confirm;
        }

        public string Name => "search_replace_in_file";
        public string Description => "在文件中做精确的字符串替换（old_str 必须在文件中唯一出现，否则会失败）。用于小范围、精确的代码修改，比整文件重写更安全。执行前会向用户展示 diff 并等待确认。";

        public JObject ParametersSchema => new JObject
        {
            ["type"] = "object",
            ["properties"] = new JObject
            {
                ["path"] = new JObject { ["type"] = "string", ["description"] = "相对于解决方案根目录的文件路径" },
                ["old_str"] = new JObject { ["type"] = "string", ["description"] = "要被替换的原始文本，必须在文件中精确且唯一匹配" },
                ["new_str"] = new JObject { ["type"] = "string", ["description"] = "替换后的文本" }
            },
            ["required"] = new JArray("path", "old_str", "new_str")
        };

        public async Task<string> ExecuteAsync(JObject arguments)
        {
            string relativePath = (string)arguments["path"];
            string oldStr = (string)arguments["old_str"];
            string newStr = (string)arguments["new_str"] ?? "";

            string root = await SolutionContext.GetSolutionRootAsync();
            string fullPath = SolutionContext.ResolveSafePath(root, relativePath);

            if (!File.Exists(fullPath))
            {
                return $"[错误] 文件不存在: {relativePath}";
            }

            string content = File.ReadAllText(fullPath);
            int firstIndex = content.IndexOf(oldStr, System.StringComparison.Ordinal);
            if (firstIndex < 0)
            {
                return "[错误] old_str 在文件中未找到，未做任何修改。请重新读取文件确认精确内容。";
            }
            int secondIndex = content.IndexOf(oldStr, firstIndex + 1, System.StringComparison.Ordinal);
            if (secondIndex >= 0)
            {
                return "[错误] old_str 在文件中出现了多次，无法确定替换哪一处。请提供更长、更唯一的上下文后重试。";
            }

            string updated = content.Substring(0, firstIndex) + newStr + content.Substring(firstIndex + oldStr.Length);

            bool approved = _confirm == null || await _confirm(relativePath, content, updated);
            if (!approved)
            {
                return $"[已取消] 用户拒绝了对 {relativePath} 的替换。";
            }

            File.WriteAllText(fullPath, updated);
            return $"已在 {relativePath} 中完成 1 处替换。";
        }
    }
}
