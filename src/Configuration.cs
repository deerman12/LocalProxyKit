using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

internal sealed class Configuration
{
    internal readonly string Profile, EnvFile;
    internal Configuration(string profile, string envFile)
    {
        Profile = Path.GetFullPath(profile);
        EnvFile = Path.GetFullPath(envFile);
    }

    internal static Configuration Current()
    {
        string user = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (String.IsNullOrWhiteSpace(user) || String.IsNullOrWhiteSpace(local))
            throw new InvalidOperationException(Lang.Pick("无法识别当前 Windows 用户目录。",
                "Windows user folders could not be located."));
        string home = Path.Combine(user, ".codex");
        string custom = Environment.GetEnvironmentVariable("CODEX_HOME");
        if (!String.IsNullOrWhiteSpace(custom) &&
            !String.Equals(Path.GetFullPath(custom).TrimEnd('\\'), home, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(Lang.Pick("检测到自定义 CODEX_HOME。此工具仅支持默认用户目录。",
                "A custom CODEX_HOME was detected. Only the default user folder is supported."));
        return new Configuration(PackagePath.Preferences(local),Path.Combine(home, ".env"));
    }

    const string Suffix = ".codex-native-v3-";
    const int MaxBytes = 16 * 1024 * 1024;
    static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);

    internal static void CheckPath(string file, bool directory=false)
    {
        if (file.StartsWith(@"\\",StringComparison.Ordinal) ||
            new DriveInfo(Path.GetPathRoot(file)).DriveType!=DriveType.Fixed)
            throw new InvalidOperationException(Lang.Pick("仅支持本机文件。", "Only local files are supported."));
        var paths = new Stack<string>();
        for (string path = file; path != null; path = Path.GetDirectoryName(path)) paths.Push(path);
        foreach (string path in paths) {
            try {
                var attrs = File.GetAttributes(path);
                if ((attrs & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidOperationException(Lang.Pick("检测到目录或文件链接，已停止。",
                        "Linked configuration files and folders are not supported."));
                if (path == file && !directory && (attrs & FileAttributes.Directory) != 0)
                    throw new InvalidOperationException(Lang.Pick("配置文件的位置已被目录占用。",
                        "A folder occupies a configuration file path."));
            } catch (FileNotFoundException) { } catch (DirectoryNotFoundException) { }
        }
    }
    internal static string Read(string file)
    {
        CheckPath(file);
        try {
            var info = new FileInfo(file);
            if (info.Length > MaxBytes) throw new InvalidOperationException(Lang.Pick("配置文件超过 16 MB。", "Configuration file exceeds 16 MB."));
            string text = Utf8.GetString(File.ReadAllBytes(file));
            if (text.Contains("\0")) throw new InvalidOperationException(Lang.Pick(
                "不支持该文本格式。请检查文件是否为 UTF-8。", "Unsupported text format. Check that your file is UTF-8."));
            return text;
        } catch (FileNotFoundException) { return null; }
    }

    // Read v2 and v3 adjacent backups. The backup's port is independent of the current listener.
    sealed class BackupInfo
    {
        internal string FileName;
        internal int Port;
        internal bool Both, WasNew;
    }
    static BackupInfo Backup(string path)
    {
        CheckPath(path);
        string dir = Path.GetDirectoryName(path);
        if (!Directory.Exists(dir)) return null;
        var name = Path.GetFileName(path);
        var pattern = new Regex("^" + Regex.Escape(name) +
            @"\.codex-native-v(?<version>[23])-(?<port>[0-9]{1,5})(?<both>-both)?(?<new>-new)?\.bak\z",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        var hits = Directory.GetFiles(dir,name+".codex-native-v*.bak").Where(p => pattern.IsMatch(Path.GetFileName(p))).ToArray();
        if (hits.Length > 1) throw new InvalidOperationException(Lang.Pick("有多份配置记录，无法安全判断，请检查备份。",
            "Multiple backups found for the same file. Check the backups before continuing."));
        if (hits.Length == 0) return null;
        var parts = pattern.Match(Path.GetFileName(hits[0])).Groups;
        if (parts["both"].Success && parts["version"].Value != "3")
            throw new InvalidOperationException(Lang.Pick("无法识别本地备份名称。", "Unrecognized local backup name."));
        return new BackupInfo { FileName=hits[0], Port=Int32.Parse(parts["port"].Value),
            Both=parts["both"].Success, WasNew=parts["new"].Success };
    }
    // A v2 backup has no pair marker. Only the files with backups are eligible for undo.
    Dictionary<string,BackupInfo> Backups()
    {
        var profile = Backup(Profile);
        var env = Backup(EnvFile);
        if ((profile != null && profile.Both) || (env != null && env.Both)) {
            if (profile == null || env == null || !profile.Both || !env.Both || profile.Port != env.Port)
                throw new InvalidOperationException(Lang.Pick(
                    "双文件备份缺失或端口不一致。请找回同一端口的两份 -both 备份后重试。",
                    "Paired backups are incomplete or inconsistent. Restore both -both backups for the same port."));
        }
        return new Dictionary<string,BackupInfo> { {Profile,profile}, {EnvFile,env} };
    }
    internal bool CanUndo { get { return Backups().Values.Any(x => x != null); } }

    internal sealed class Change
    {
        internal string Path, Before, After, BackupFile, BackupData;
    }
    internal sealed class Plan
    {
        internal readonly List<Change> Files = new List<Change>();
        internal readonly Dictionary<string,string> Originals = new Dictionary<string,string>();
        internal bool Replaces, Undo;
        internal bool Changes(string path) { return Files.Any(f => f.Path == path); }
        internal bool SameAs(Plan other)
        {
            return other != null && Undo == other.Undo && Replaces == other.Replaces &&
                Originals.Count == other.Originals.Count &&
                Originals.All(kv => other.Originals.ContainsKey(kv.Key) && other.Originals[kv.Key] == kv.Value) &&
                Files.Count == other.Files.Count && Files.Zip(other.Files,(a,b) =>
                    a.Path == b.Path && a.Before == b.Before && a.After == b.After &&
                    a.BackupFile == b.BackupFile && a.BackupData == b.BackupData).All(x => x);
        }
    }

    internal Plan Prepare(int port, bool undo)
    {
        var plan = new Plan { Undo=undo };
        if (!undo) {
            Settings.Endpoint(port);
            CheckPath(Profile);
            CheckPath(EnvFile);
            if (!File.Exists(Profile) || !Directory.Exists(Path.GetDirectoryName(EnvFile)))
                throw new InvalidOperationException(Lang.Pick(
                    "请先从开始菜单打开商店版 ChatGPT / Codex，使用一次 Codex 后从托盘退出。",
                    "Open the Microsoft Store app from Start, use Codex once, then quit it from the tray."));
        }
        var backups = Backups();
        foreach (string path in new[] { Profile, EnvFile }) {
            var info = backups[path];
            if (undo && info == null) continue;
            string before = Read(path);
            plan.Originals.Add(path, before);
            string after, stored, backup = null;
            if (undo) {
                backup = info.FileName;
                int savedPort = info.Port;
                Settings.Endpoint(savedPort);
                bool wasNew = info.WasNew;
                stored = Read(backup);
                if (stored == null || (wasNew && (path != EnvFile || stored.Length != 0)))
                    throw new InvalidOperationException(Lang.Pick("本地备份缺失或无效，已停止撤销。",
                        "A backup is missing or invalid. Undo stopped."));
                if (before == null && !wasNew)
                    throw new InvalidOperationException(Lang.Pick("原配置文件缺失，已保留所有备份。请先确认文件位置。",
                        "An original file is missing. All backups were kept. Check the file location."));
                if (before == null) after = null;
                else if (path == Profile) after = Settings.UndoPreferences(before, stored, savedPort);
                else {
                    after = Settings.UndoEnv(before, stored, savedPort);
                    bool ignored;
                    if (wasNew && after == "" && before == Settings.Env("",savedPort,out ignored)) after = null;
                }
            } else {
                if (path == Profile) after = Settings.Preferences(before, port);
                else after = Settings.Env(before ?? "", port, out plan.Replaces);
                if (before == after) continue;
                if (info != null)
                    throw new InvalidOperationException(Lang.Pick("检测到上次的配置备份。请先撤销旧配置，再重新配置。",
                        "Previous setup found. Undo it before applying a new configuration."));
                stored = before ?? "";
            }
            if (after != null && Utf8.GetByteCount(after) > MaxBytes)
                throw new InvalidOperationException(Lang.Pick("配置文件超过 16 MB。", "Configuration file exceeds 16 MB."));
            plan.Files.Add(new Change { Path=path, Before=before, After=after, BackupFile=backup, BackupData=stored });
        }
        if (!undo) {
            string mark = plan.Files.Count == 2 ? "-both" : "";
            foreach (var c in plan.Files)
                c.BackupFile = c.Path + Suffix + port + mark + (c.Before == null ? "-new" : "") + ".bak";
        }
        return plan;
    }
    static void RequireSame(string file, string expected)
    {
        if (!String.Equals(expected,Read(file),StringComparison.Ordinal))
            throw new InvalidOperationException(Lang.Pick("文件已变化，请先退出 Codex 后重新检查。",
                "A file changed. Quit Codex and check again."));
    }
    static void Replace(string dest, string before, string after)
    {
        RequireSame(dest,before);
        if (before == after) return;
        if (after == null) { File.Delete(dest); return; }
        string tmp = dest + "." + Guid.NewGuid().ToString("N") + ".tmp";
        bool created = false;
        try {
            using (var file = new FileStream(tmp, FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                created = true;
                var data = Utf8.GetBytes(after);
                file.Write(data,0,data.Length);
                file.Flush(true);
            }
            RequireSame(tmp,after);
            RequireSame(dest,before);
            if (before == null) File.Move(tmp,dest);
            else File.Replace(tmp,dest,null);
            created = false;
        } finally { if (created && File.Exists(tmp)) File.Delete(tmp); }
    }
    static void RequireClosed(Func<bool> isRunning)
    {
        if (isRunning()) throw new InvalidOperationException(Lang.Pick(
            "请保存工作，从托盘退出 ChatGPT / Codex，并关闭 Codex 命令行。",
            "Save your work, quit ChatGPT / Codex from the tray and close Codex CLI sessions."));
    }
    internal static void Commit(Plan plan, Func<bool> isRunning)
    {
        RequireClosed(isRunning);
        var created = new List<Change>();
        var done = new List<Change>();
        try {
            foreach (var file in plan.Originals) RequireSame(file.Key,file.Value);
            foreach (var c in plan.Files) {
                if (!plan.Undo) {
                    if (Backup(c.Path) != null) throw new InvalidOperationException(Lang.Pick(
                        "检测到新备份，请重新检查。", "A new backup was found. Check again."));
                    Replace(c.BackupFile,null,c.BackupData);
                    created.Add(c);
                }
                RequireSame(c.BackupFile,c.BackupData);
            }
            foreach (var c in plan.Files) {
                RequireClosed(isRunning);
                RequireSame(c.BackupFile,c.BackupData);
                Replace(c.Path,c.Before,c.After);
                done.Add(c);
            }
            foreach (var c in plan.Files) RequireSame(c.Path,c.After);
            foreach (var file in plan.Originals)
                if (!plan.Changes(file.Key)) RequireSame(file.Key,file.Value);
        } catch {
            bool failed = false;
            done.Reverse();
            foreach (var c in done) {
                try { Replace(c.Path,c.After,c.Before); } catch { failed = true; }
            }
            if (!failed) {
                foreach (var c in created) {
                    try { Replace(c.BackupFile,c.BackupData,null); } catch { failed = true; }
                }
            }
            if (failed) throw new InvalidOperationException(Lang.Pick(
                "回退未完成，请先核对配置文件及本地备份再启动 Codex。",
                "Rollback was incomplete. Check configuration files and local backups before starting Codex."));
            throw;
        }
        if (plan.Undo) {
            foreach (var c in plan.Files) {
                try { Replace(c.BackupFile,c.BackupData,null); }
                catch { throw new InvalidOperationException(Lang.Pick(
                    "原有设置已恢复，部分本地备份未能清理。",
                    "Settings were restored, but some backups could not be removed.")); }
            }
        }
    }
}
