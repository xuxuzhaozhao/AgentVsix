using System;
using System.Collections.Generic;

namespace AgentVsix.Agent
{
    /// <summary>
    /// 极简的行级 diff（基于 LCS），只为在确认弹窗里让人看清楚"改了什么"，
    /// 不追求跟 git diff 完全一致的格式。对超大文件会跳过逐行比较，避免 O(n*m) 太慢/太占内存。
    /// </summary>
    internal static class DiffUtil
    {
        private const int MaxLinesForFullDiff = 1500;

        public static List<(char Kind, string Line)> ComputeDiff(string oldText, string newText)
        {
            string[] a = SplitLines(oldText);
            string[] b = SplitLines(newText);

            var result = new List<(char, string)>();

            if (a.Length > MaxLinesForFullDiff || b.Length > MaxLinesForFullDiff)
            {
                result.Add(('!', $"[文件较大（旧 {a.Length} 行 / 新 {b.Length} 行），跳过逐行比对，请直接核对下方内容]"));
                foreach (var line in a) result.Add(('-', line));
                foreach (var line in b) result.Add(('+', line));
                return result;
            }

            int n = a.Length, m = b.Length;
            int[,] dp = new int[n + 1, m + 1];
            for (int i = n - 1; i >= 0; i--)
            {
                for (int j = m - 1; j >= 0; j--)
                {
                    dp[i, j] = a[i] == b[j] ? dp[i + 1, j + 1] + 1 : Math.Max(dp[i + 1, j], dp[i, j + 1]);
                }
            }

            int x = 0, y = 0;
            while (x < n && y < m)
            {
                if (a[x] == b[y])
                {
                    result.Add((' ', a[x]));
                    x++; y++;
                }
                else if (dp[x + 1, y] >= dp[x, y + 1])
                {
                    result.Add(('-', a[x]));
                    x++;
                }
                else
                {
                    result.Add(('+', b[y]));
                    y++;
                }
            }
            while (x < n) { result.Add(('-', a[x])); x++; }
            while (y < m) { result.Add(('+', b[y])); y++; }

            return result;
        }

        private static string[] SplitLines(string text)
        {
            return (text ?? "").Replace("\r\n", "\n").Split('\n');
        }
    }
}
