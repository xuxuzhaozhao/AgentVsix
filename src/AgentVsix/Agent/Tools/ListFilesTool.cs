using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace AgentVsix.Agent.Tools
{
    internal class ListFilesTool : IAgentTool
    {
        private static readonly string[] IgnoredDirs = { "bin", "obj", ".git", ".vs", "node_modules", "packages" };

        public string Name => "list_files";
        public string Description => "列出解决方案目录（或指定子目录）下的文件，可选按通配符过滤，例如 *.cs。默认递归但会跳过 bin/obj/.git 等目录。";

        public JObject ParametersSchema => new JObject
        {
            ["type"] = "object",
            ["properties"] = new JObject
            {
                ["path"] = new JObject { ["type"] = "string", ["description"] = "相对子目录，留空表示解决方案根目录" },
                ["pattern"] = new JObject { ["type"] = "string", ["description"] = "通配符过滤，例如 *.cs，留空表示全部文件" },
                ["max_results"] = new JObject { ["type"] = "integer", ["description"] = "最多返回多少条，默认 200" }
            },
            ["required"] = new JArray()
        };

        public async Task<string> ExecuteAsync(JObject arguments)
        {
            string relativePath = (string)arguments["path"] ?? "";
            string pattern = (string)arguments["pattern"] ?? "*";
            int maxResults = arguments["max_results"]?.Value<int>() ?? 200;

            string root = await SolutionContext.GetSolutionRootAsync();
            string startDir = string.IsNullOrWhiteSpace(relativePath)
                ? root
                : SolutionContext.ResolveSafePath(root, relativePath);

            if (!Directory.Exists(startDir))
            {
                return $"[错误] 目录不存在: {relativePath}";
            }

            var sb = new StringBuilder();
            int count = 0;
            foreach (var file in EnumerateFiles(startDir, pattern))
            {
                if (count >= maxResults)
                {
                    sb.AppendLine($"...(结果已超过 {maxResults} 条，已截断，请缩小范围重试)");
                    break;
                }
                string rel = SolutionContext.GetRelativePath(root, file).Replace('\\', '/');
                sb.AppendLine(rel);
                count++;
            }

            return sb.Length == 0 ? "(没有匹配的文件)" : sb.ToString();
        }

        private static System.Collections.Generic.IEnumerable<string> EnumerateFiles(string dir, string pattern)
        {
            IEnumerable<string> files;
            try
            {
                files = Directory.EnumerateFiles(dir, pattern);
            }
            catch
            {
                yield break;
            }
            foreach (var f in files)
            {
                yield return f;
            }

            foreach (var sub in Directory.EnumerateDirectories(dir))
            {
                string name = Path.GetFileName(sub);
                if (IgnoredDirs.Contains(name, StringComparer.OrdinalIgnoreCase))
                {
                    continue;
                }
                foreach (var f in EnumerateFiles(sub, pattern))
                {
                    yield return f;
                }
            }
        }
    }
}
