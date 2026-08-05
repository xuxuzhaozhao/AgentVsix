using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace AgentVsix.Agent.Tools
{
    internal class SearchInFilesTool : IAgentTool
    {
        private static readonly string[] IgnoredDirs = { "bin", "obj", ".git", ".vs", "node_modules", "packages" };
        private static readonly string[] TextExtensions =
        {
            ".cs", ".xaml", ".xml", ".json", ".csproj", ".config", ".ts", ".js", ".html", ".css",
            ".md", ".txt", ".vb", ".razor", ".cshtml", ".yaml", ".yml", ".sql"
        };

        public string Name => "search_in_files";
        public string Description => "在解决方案目录下的文本文件中按关键字搜索（大小写不敏感），返回匹配的文件和行号，便于定位代码。";

        public JObject ParametersSchema => new JObject
        {
            ["type"] = "object",
            ["properties"] = new JObject
            {
                ["query"] = new JObject { ["type"] = "string", ["description"] = "要搜索的关键字或片段" },
                ["max_results"] = new JObject { ["type"] = "integer", ["description"] = "最多返回多少条匹配，默认 100" }
            },
            ["required"] = new JArray("query")
        };

        public async Task<string> ExecuteAsync(JObject arguments)
        {
            string query = (string)arguments["query"];
            int maxResults = arguments["max_results"]?.Value<int>() ?? 100;
            if (string.IsNullOrWhiteSpace(query))
            {
                return "[错误] query 不能为空。";
            }

            string root = await SolutionContext.GetSolutionRootAsync();
            var sb = new StringBuilder();
            int count = 0;

            foreach (var file in EnumerateTextFiles(root))
            {
                if (count >= maxResults) break;
                string[] lines;
                try { lines = File.ReadAllLines(file); }
                catch { continue; }

                for (int i = 0; i < lines.Length; i++)
                {
                    if (lines[i].IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        string rel = SolutionContext.GetRelativePath(root, file).Replace('\\', '/');
                        sb.AppendLine($"{rel}:{i + 1}: {lines[i].Trim()}");
                        count++;
                        if (count >= maxResults)
                        {
                            sb.AppendLine($"...(结果已超过 {maxResults} 条，已截断)");
                            break;
                        }
                    }
                }
            }

            return sb.Length == 0 ? "(没有找到匹配项)" : sb.ToString();
        }

        private static System.Collections.Generic.IEnumerable<string> EnumerateTextFiles(string dir)
        {
            IEnumerable<string> entries;
            try { entries = Directory.EnumerateFileSystemEntries(dir); }
            catch { yield break; }

            foreach (var entry in entries)
            {
                if (Directory.Exists(entry))
                {
                    string name = Path.GetFileName(entry);
                    if (IgnoredDirs.Contains(name, StringComparer.OrdinalIgnoreCase)) continue;
                    foreach (var f in EnumerateTextFiles(entry)) yield return f;
                }
                else
                {
                    if (TextExtensions.Contains(Path.GetExtension(entry), StringComparer.OrdinalIgnoreCase))
                    {
                        yield return entry;
                    }
                }
            }
        }
    }
}
