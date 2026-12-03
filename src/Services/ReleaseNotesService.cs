// ============================================================================
// 模块名称: ReleaseNotesService.cs
// 所属区域: Services (后台服务层)
// 核心职责:
//   3.0 离线化后的本地更新日志服务：只读取 exe 同目录的 CHANGELOG.md，
//   解析为 ReleaseNoteEntry 列表，供「关于 → 本地更新日志」只读滚动区展示。
//   不含任何网络请求、下载、PE 头 / SHA256 校验、跨版本聚合与直链解析。
// 依赖关系: ReleaseNoteEntry（纯离线，无外部依赖）
//
// ⚠️ AI 维护准则 (AI MAINTENANCE DIRECTIVE - DO NOT REMOVE) ⚠️:
// 1. [离线铁律]: 本文件严禁引入任何网络类型（HTTP 客户端 / 证书回调一律不允许出现）。
// 2. [C# 5 兼容铁律]: 严禁使用 C# 6+ 语法。
// 3. [编码格式锁定]: 本文件必须严格保存为【UTF-8 with BOM】编码。
// ============================================================================

using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;

namespace RazerBatteryTray
{
    /// <summary>
    /// [3.0] 本地更新日志解析服务。
    /// 数据源只有一个：可执行文件同目录下的 CHANGELOG.md（可选文件，缺失时返回空列表）。
    /// </summary>
    public static class ReleaseNotesService
    {
        /// <summary>版本横幅前缀，ModernDarkScrollPanel 依赖该常量做分成渲染。</summary>
        public const string VersionBannerPrefix = "@@VERSION@@";

        /// <summary>本地日志文件名（相对 exe 目录）。</summary>
        public const string ChangelogFileName = "CHANGELOG.md";

        private const int MaxEntries = 12;
        private const int MaxBulletsPerEntry = 30;

        private static readonly object _cacheLock = new object();
        private static List<ReleaseNoteEntry> _cache = null;

        /// <summary>拼接版本横幅行：@@VERSION@@v2.4.2|2026-11-27|徽标。</summary>
        public static string FormatVersionBanner(string version, string releaseDate, string badgeText)
        {
            string clean = CleanVersion(version);
            string verTitle = clean.Length == 0 ? (version == null ? string.Empty : version.Trim()) : ("v" + clean);
            if (verTitle.Length == 0) return VersionBannerPrefix + "||" + (badgeText == null ? string.Empty : badgeText);
            return VersionBannerPrefix + verTitle + "|" + (releaseDate == null ? string.Empty : releaseDate) + "|" + (badgeText == null ? string.Empty : badgeText);
        }

        /// <summary>把 "v2.4.2" / "2.4.2.0" / "[未发布]" 归一成可加 v 前缀的版本号，非数字版本返回空串。</summary>
        public static string CleanVersion(string version)
        {
            if (string.IsNullOrEmpty(version)) return string.Empty;
            string clean = version.Trim().TrimStart('v', 'V');
            int sp = clean.IndexOf(' ');
            if (sp > 0) clean = clean.Substring(0, sp);
            bool hasDigit = false;
            for (int i = 0; i < clean.Length; i++)
            {
                char c = clean[i];
                if (c >= '0' && c <= '9') { hasDigit = true; continue; }
                if (c != '.') return string.Empty;
            }
            return hasDigit ? clean : string.Empty;
        }

        /// <summary>解析目标文件路径：优先 exe 所在目录，回退当前域基准目录。</summary>
        public static string GetChangelogPath()
        {
            // 测试/便携场景：允许显式指定日志目录（生产环境不设置该变量，行为不变）
            string overrideDir = Environment.GetEnvironmentVariable("FERRISPULSE_CHANGELOG_DIR");
            if (!string.IsNullOrEmpty(overrideDir))
            {
                try
                {
                    if (Directory.Exists(overrideDir)) return Path.Combine(overrideDir, ChangelogFileName);
                }
                catch { }
            }

            string baseDir = null;
            try
            {
                string loc = Assembly.GetExecutingAssembly().Location;
                if (!string.IsNullOrEmpty(loc)) baseDir = Path.GetDirectoryName(loc);
            }
            catch { baseDir = null; }
            if (string.IsNullOrEmpty(baseDir)) baseDir = AppDomain.CurrentDomain.BaseDirectory;
            if (string.IsNullOrEmpty(baseDir)) return string.Empty;
            return Path.Combine(baseDir, ChangelogFileName);
        }

        /// <summary>读取并解析本地 CHANGELOG.md（带进程内缓存，文件缺失返回空列表）。</summary>
        public static List<ReleaseNoteEntry> LoadLocalReleaseNotes()
        {
            lock (_cacheLock)
            {
                if (_cache != null) return Clone(_cache);
            }

            List<ReleaseNoteEntry> parsed = new List<ReleaseNoteEntry>();
            try
            {
                string path = GetChangelogPath();
                if (path.Length > 0 && File.Exists(path))
                {
                    parsed = ParseChangelog(File.ReadAllText(path, Encoding.UTF8));
                }
            }
            catch
            {
                parsed = new List<ReleaseNoteEntry>();
            }

            lock (_cacheLock)
            {
                _cache = parsed;
                return Clone(parsed);
            }
        }

        /// <summary>清空缓存（测试与文件变更后调用）。</summary>
        public static void InvalidateCache()
        {
            lock (_cacheLock)
            {
                _cache = null;
            }
        }

        /// <summary>把条目列表摊平成滚动面板可直接渲染的行（横幅行 + 要点行）。</summary>
        public static List<string> BuildDisplayLines(System.Collections.IList entries)
        {
            List<string> lines = new List<string>();
            if (entries == null) return lines;
            for (int i = 0; i < entries.Count; i++)
            {
                ReleaseNoteEntry entry = entries[i] as ReleaseNoteEntry;
                if (entry == null) continue;
                string badge = CleanVersion(entry.Version).Length == 0 ? entry.Version : string.Empty;
                lines.Add(FormatVersionBanner(entry.Version, entry.ReleaseDate, badge));
                if (entry.Changelog != null)
                {
                    for (int j = 0; j < entry.Changelog.Count; j++)
                    {
                        string bullet = entry.Changelog[j];
                        if (!string.IsNullOrEmpty(bullet)) lines.Add("· " + bullet);
                    }
                }
            }
            return lines;
        }

        private static List<ReleaseNoteEntry> ParseChangelog(string text)
        {
            List<ReleaseNoteEntry> result = new List<ReleaseNoteEntry>();
            if (string.IsNullOrEmpty(text)) return result;

            string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            ReleaseNoteEntry current = null;

            for (int i = 0; i < lines.Length && result.Count < MaxEntries; i++)
            {
                string raw = lines[i];
                string line = raw == null ? string.Empty : raw.Trim();

                if (line.StartsWith("## "))
                {
                    ReleaseNoteEntry header = ParseSectionHeader(line);
                    if (header != null)
                    {
                        result.Add(header);
                        current = header;
                    }
                    else
                    {
                        current = null;
                    }
                    continue;
                }

                if (current == null) continue;
                if (current.Changelog.Count >= MaxBulletsPerEntry) continue;

                if (line.StartsWith("### ") || line.StartsWith("#### "))
                {
                    string sub = CleanInline(line.Substring(line.IndexOf(' ') + 1));
                    if (sub.Length > 0) current.Changelog.Add("【" + sub + "】");
                    continue;
                }

                if (line.StartsWith("- "))
                {
                    string bullet = CleanInline(line.Substring(2));
                    if (bullet.Length > 0) current.Changelog.Add(bullet);
                    continue;
                }

                if (line.Length > 0 && !line.StartsWith("#") && !line.StartsWith("|") && !line.StartsWith("---") && !line.StartsWith(">"))
                {
                    // 段落正文并入上一条要点，保持条目可读
                    string body = CleanInline(line);
                    if (body.Length > 0)
                    {
                        if (current.Changelog.Count > 0)
                        {
                            int last = current.Changelog.Count - 1;
                            current.Changelog[last] = current.Changelog[last] + " " + body;
                        }
                        else
                        {
                            current.Changelog.Add(body);
                        }
                    }
                }
            }

            return result;
        }

        /// <summary>解析 "## 🚀 [v2.4.2] - 2026-11-27 (摘要)" 形式的章节标题。</summary>
        private static ReleaseNoteEntry ParseSectionHeader(string line)
        {
            string body = line.Substring(3).Trim();
            int open = body.IndexOf('[');
            if (open < 0) return null;
            int close = body.IndexOf(']', open + 1);
            if (close <= open) return null;

            string version = body.Substring(open + 1, close - open - 1).Trim();
            if (version.Length == 0) return null;

            string rest = body.Substring(close + 1).Trim();
            string date = string.Empty;
            string summary = string.Empty;

            if (rest.StartsWith("-")) rest = rest.Substring(1).Trim();

            int paren = rest.IndexOf('(');
            string head = paren >= 0 ? rest.Substring(0, paren).Trim() : rest;
            if (paren >= 0)
            {
                int closeParen = rest.LastIndexOf(')');
                if (closeParen > paren) summary = CleanInline(rest.Substring(paren + 1, closeParen - paren - 1));
            }
            if (head.Length > 0) date = head;

            ReleaseNoteEntry entry = new ReleaseNoteEntry();
            entry.Version = version;
            entry.ReleaseDate = date;
            entry.Summary = summary;
            return entry;
        }

        /// <summary>去掉行内 Markdown 强调/代码标记，保留纯文本。</summary>
        private static string CleanInline(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            string s = text.Replace("**", string.Empty).Replace("``", string.Empty).Replace("`", string.Empty);
            s = s.Replace("~~", string.Empty);
            return s.Trim();
        }

        private static List<ReleaseNoteEntry> Clone(IList<ReleaseNoteEntry> src)
        {
            List<ReleaseNoteEntry> list = new List<ReleaseNoteEntry>();
            if (src == null) return list;
            for (int i = 0; i < src.Count; i++)
            {
                ReleaseNoteEntry e = src[i];
                if (e == null) continue;
                ReleaseNoteEntry copy = new ReleaseNoteEntry();
                copy.Version = e.Version;
                copy.ReleaseDate = e.ReleaseDate;
                copy.Summary = e.Summary;
                if (e.Changelog != null)
                {
                    for (int j = 0; j < e.Changelog.Count; j++) copy.Changelog.Add(e.Changelog[j]);
                }
                list.Add(copy);
            }
            return list;
        }
    }
}
