using System;
using System.IO;
using EnvDTE;
using EnvDTE80;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;

namespace AgentVsix.Agent.Tools
{
    /// <summary>
    /// 封装通过 DTE 访问当前解决方案的常用操作。所有方法都必须在 UI 线程调用，
    /// 内部会自行切换到主线程。统一返回 DTE2（EnvDTE80），因为 ToolWindows/ErrorList
    /// 这些成员只存在于 DTE2 上，基础的 EnvDTE.DTE 接口没有。
    /// </summary>
    internal static class SolutionContext
    {
        public static async System.Threading.Tasks.Task<DTE2> GetDteAsync()
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            return Package.GetGlobalService(typeof(SDTE)) as DTE2;
        }

        /// <summary>解决方案根目录，作为所有相对路径工具的基准目录。</summary>
        public static async System.Threading.Tasks.Task<string> GetSolutionRootAsync()
        {
            var dte = await GetDteAsync();
            var solutionPath = dte?.Solution?.FullName;
            if (string.IsNullOrEmpty(solutionPath))
            {
                throw new InvalidOperationException("当前没有打开解决方案。");
            }
            return Path.GetDirectoryName(solutionPath);
        }

        /// <summary>
        /// 把模型给出的相对路径解析为绝对路径，并确保不会跳出解决方案目录（防止越权访问）。
        /// </summary>
        public static string ResolveSafePath(string solutionRoot, string relativeOrAbsolutePath)
        {
            if (string.IsNullOrWhiteSpace(relativeOrAbsolutePath))
            {
                throw new ArgumentException("路径不能为空。");
            }

            string full = Path.IsPathRooted(relativeOrAbsolutePath)
                ? Path.GetFullPath(relativeOrAbsolutePath)
                : Path.GetFullPath(Path.Combine(solutionRoot, relativeOrAbsolutePath));

            string rootFull = Path.GetFullPath(solutionRoot);
            if (!full.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase))
            {
                throw new UnauthorizedAccessException($"路径 '{relativeOrAbsolutePath}' 超出了解决方案目录范围，已拒绝。");
            }
            return full;
        }

        /// <summary>
        /// .NET Framework (net472) 没有 Path.GetRelativePath（那是 .NET Core 2.1+ 才有的 API），
        /// 这里用 Uri 自己实现一个等价的相对路径计算。
        /// </summary>
        public static string GetRelativePath(string basePath, string fullPath)
        {
            string baseFull = AppendDirectorySeparator(Path.GetFullPath(basePath));
            string targetFull = Path.GetFullPath(fullPath);

            var baseUri = new Uri(baseFull);
            var targetUri = new Uri(targetFull);

            string relative = Uri.UnescapeDataString(baseUri.MakeRelativeUri(targetUri).ToString());
            return relative.Replace('/', Path.DirectorySeparatorChar);
        }

        private static string AppendDirectorySeparator(string path)
        {
            if (!path.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal) &&
                !path.EndsWith(Path.AltDirectorySeparatorChar.ToString(), StringComparison.Ordinal))
            {
                return path + Path.DirectorySeparatorChar;
            }
            return path;
        }
    }
}
