using System.Diagnostics;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace AgentVsix.Agent.Tools
{
    /// <summary>
    /// 在解决方案目录下执行任意 shell 命令（例如 dotnet test / dotnet restore）。
    /// 出于安全考虑，默认在设置里关闭，需要用户显式打开"允许执行 Shell 命令"。
    /// </summary>
    internal class RunCommandTool : IAgentTool
    {
        public string Name => "run_command";
        public string Description => "在解决方案根目录下执行一条 shell 命令并返回标准输出/错误（例如 dotnet test、dotnet restore）。需要用户在设置中显式开启该权限。";

        public JObject ParametersSchema => new JObject
        {
            ["type"] = "object",
            ["properties"] = new JObject
            {
                ["command"] = new JObject { ["type"] = "string", ["description"] = "要执行的完整命令行，例如 dotnet test" },
                ["timeout_seconds"] = new JObject { ["type"] = "integer", ["description"] = "超时时间（秒），默认 60" }
            },
            ["required"] = new JArray("command")
        };

        public async Task<string> ExecuteAsync(JObject arguments)
        {
            string command = (string)arguments["command"];
            int timeoutSeconds = arguments["timeout_seconds"]?.Value<int>() ?? 60;
            string root = await SolutionContext.GetSolutionRootAsync();

            var psi = new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = $"/c {command}",
                WorkingDirectory = root,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            var stdout = new StringBuilder();
            var stderr = new StringBuilder();

            using (var process = new Process { StartInfo = psi })
            {
                process.OutputDataReceived += (s, e) => { if (e.Data != null) stdout.AppendLine(e.Data); };
                process.ErrorDataReceived += (s, e) => { if (e.Data != null) stderr.AppendLine(e.Data); };
                process.Start();
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();

                bool finished = await Task.Run(() => process.WaitForExit(timeoutSeconds * 1000));
                if (!finished)
                {
                    try { process.Kill(); } catch { /* 忽略 */ }
                    return $"[超时] 命令执行超过 {timeoutSeconds} 秒，已被终止。已产生的输出：\n{stdout}\n{stderr}";
                }

                return $"退出码: {process.ExitCode}\n--- stdout ---\n{stdout}\n--- stderr ---\n{stderr}";
            }
        }
    }
}
