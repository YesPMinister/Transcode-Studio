using System;
using System.Collections.Generic;
using System.Text;

namespace TranscodeStudio.Services
{
    /// <summary>
    /// .NET Framework 没有 ProcessStartInfo.ArgumentList，
    /// 自己按 Windows 的 CreateProcess 规则拼参数串，路径带空格也不会被切碎。
    /// </summary>
    public static class ProcArgs
    {
        public static string Join(IEnumerable<string> arguments)
        {
            var sb = new StringBuilder();

            foreach (var arg in arguments)
            {
                if (sb.Length > 0)
                    sb.Append(' ');

                sb.Append(Quote(arg ?? string.Empty));
            }

            return sb.ToString();
        }

        /// <summary>必要时加引号：空串、含空格/制表/引号的一律包起来。</summary>
        public static string Quote(string value)
        {
            if (value.Length > 0 && value.IndexOfAny(new[] { ' ', '\t', '\n', '\v', '"' }) < 0)
                return value;

            var sb = new StringBuilder();
            sb.Append('"');

            var backslashes = 0;

            foreach (var c in value)
            {
                if (c == '\\')
                {
                    backslashes++;
                    continue;
                }

                if (c == '"')
                {
                    // 引号前的反斜杠要翻倍，再补一个转义引号
                    sb.Append('\\', backslashes * 2 + 1).Append('"');
                    backslashes = 0;
                    continue;
                }

                if (backslashes > 0)
                {
                    sb.Append('\\', backslashes);
                    backslashes = 0;
                }

                sb.Append(c);
            }

            // 结尾的反斜杠会吃掉收尾引号，也要翻倍
            if (backslashes > 0)
                sb.Append('\\', backslashes * 2);

            sb.Append('"');
            return sb.ToString();
        }
    }
}
