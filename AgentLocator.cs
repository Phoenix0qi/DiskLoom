using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace DirectoryAtlas
{
    internal sealed class AgentBinary
    {
        public string Exe, Prefix = "";
        public bool Electron;
    }

    // Only use known installation layouts. Never search the viewed folder, the
    // working directory or arbitrary PATH entries, and never invoke shell shims.
    internal static class AgentLocator
    {
        const string Uninstall = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\";
        const string HarnessKey = "1bf39983-50d0-5fe0-9ef4-cece76f67c5e";
        const string ClaudeKey = "Anthropic.ClaudeCode_Microsoft.Winget.Source_8wekyb3d8bbwe";
        const string CodexKey = "OpenAI.Codex_Microsoft.Winget.Source_8wekyb3d8bbwe";

        static string Folder(Environment.SpecialFolder name) { return Environment.GetFolderPath(name); }

        static T Try<T>(Func<T> get) where T : class
        {
            try { return get(); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (SecurityException) { }
            catch (ArgumentException) { }
            catch (NotSupportedException) { }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
            return null;
        }

        // Reject network paths, drive-relative paths, NTFS streams and links
        // (including links on parent folders). For WinGet we use the package
        // itself, not its symbolic link under WinGet\Links.
        static string Local(string path, bool folder)
        {
            if (String.IsNullOrEmpty(path) || !Regex.IsMatch(path, @"^[A-Za-z]:\\") ||
                path.IndexOf(':',2)>=0 || path.IndexOf('"')>=0) return null;
            string full=Path.GetFullPath(path).TrimEnd('\\');
            if (!String.Equals(full,path.TrimEnd('\\'),StringComparison.OrdinalIgnoreCase) || full.Length<=3) return null;
            string current=full.Substring(0,3);
            if (new DriveInfo(current).DriveType!=DriveType.Fixed) return null;
            foreach (string part in full.Substring(3).Split('\\'))
            {
                current=Path.Combine(current,part);
                if ((File.GetAttributes(current)&FileAttributes.ReparsePoint)!=0) return null;
            }
            return (folder ? Directory.Exists(full) : File.Exists(full)) ? full : null;
        }

        static AgentBinary Native(string path, string product=null)
        {
            return Try(delegate {
                var file=Local(path,false);
                if (file==null || !file.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)) return null;
                if (product!=null && FileVersionInfo.GetVersionInfo(file).ProductName!=product) return null;
                return new AgentBinary { Exe=file };
            });
        }

        static string Installed(string key,string name)
        {
            foreach (var hive in new[] { Registry.CurrentUser,Registry.LocalMachine })
            {
                var folder=Try(delegate {
                    using (var k=hive.OpenSubKey(Uninstall+key))
                    {
                        if (k==null || (k.GetValue("DisplayName") as string)!=name) return null;
                        return Local(k.GetValue("InstallLocation") as string,true);
                    }
                });
                if (folder!=null) return folder;
            }
            return null;
        }

        static AgentBinary DesktopHarness(string dir)
        {
            if (dir==null) return null;
            var binary=Native(Path.Combine(dir,"DeepSeek Harness.exe"),"DeepSeek Harness");
            if (binary==null) return null;
            var archive=Try(()=>Local(Path.Combine(dir,@"resources\app.asar"),false));
            if (archive==null) return null;
            binary.Electron=true;
            binary.Prefix="--expose-internals \"" + archive + @"\dsh\node_modules\@deepseek-ai\dsh-desktop-host\lib\cli.js" + "\" ";
            return binary;
        }

        static AgentBinary CodexNpm(string modules)
        {
            var package=Path.Combine(modules,@"@openai\codex");
            bool arm=String.Equals(Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE"),"ARM64",StringComparison.OrdinalIgnoreCase);
            foreach (var arch in arm ? new[]{"arm64","x64"} : new[]{"x64"})
            {
                var platform=@"@openai\codex-win32-"+arch;
                var target=@"vendor\"+(arch=="arm64"?"aarch64":"x86_64")+"-pc-windows-msvc";
                foreach (var root in new[] { Path.Combine(package,"node_modules",platform),Path.Combine(modules,platform),package })
                {
                    var bin=Native(Path.Combine(root,target,@"bin\codex.exe")) ?? Native(Path.Combine(root,target,@"codex\codex.exe"));
                    if (bin!=null) return bin;
                }
            }
            return null;
        }

        static AgentBinary CodexDesktop(string local)
        {
            var dir=Local(Path.Combine(local,@"OpenAI\Codex\bin"),true);
            if (dir==null) return null;
            // Desktop updates can leave several version folders behind.
            return Directory.EnumerateDirectories(dir).Where(d=>Regex.IsMatch(Path.GetFileName(d),@"^[a-fA-F0-9]{16,64}$"))
                .Select(d=>Native(Path.Combine(d,"codex.exe"))).Where(b=>b!=null)
                .OrderByDescending(b=>File.GetLastWriteTimeUtc(b.Exe)).FirstOrDefault();
        }

        static AgentBinary NodeScript(string modules,string package,string id,string nodeDir)
        {
            if (nodeDir==null) return null;
            string dir=Path.Combine(modules,package);
            string manifest=Local(Path.Combine(dir,"package.json"),false);
            if (manifest==null || new FileInfo(manifest).Length>131072) return null;
            var json=new JavaScriptSerializer { MaxJsonLength=131072, RecursionLimit=32 };
            var info=json.Deserialize<Dictionary<string,object>>(File.ReadAllText(manifest));
            object name,entry;
            if (info==null || !info.TryGetValue("name",out name) || (name as string)!=package.Replace('\\','/') ||
                !info.TryGetValue("bin",out entry)) return null;
            var bins=entry as Dictionary<string,object>;
            if (bins!=null && !bins.TryGetValue(id,out entry)) return null;
            string script=entry as string;
            if (script==null) return null;
            if (script.StartsWith("./",StringComparison.Ordinal)) script=script.Substring(2);
            if (!Regex.IsMatch(script,@"\A(?:[a-zA-Z0-9_-]+/){0,5}[a-zA-Z0-9_-]+\.[cm]?js\z")) return null;
            script=Local(Path.Combine(dir,script.Replace('/','\\')),false);
            if (script==null) return null;
            var node=Native(Path.Combine(nodeDir,"node.exe"),"Node.js");
            if (node!=null) node.Prefix="\""+script+"\" ";
            return node;
        }

        internal static AgentBinary Find(string id)
        {
            if (id!="codex" && id!="claude" && id!="dsh") return null;
            var local=Folder(Environment.SpecialFolder.LocalApplicationData);
            var programs=Folder(Environment.SpecialFolder.ProgramFiles);
            var roaming=Folder(Environment.SpecialFolder.ApplicationData);
            var home=Folder(Environment.SpecialFolder.UserProfile);
            if (id=="dsh")
            {
                var binary=DesktopHarness(Installed(HarnessKey,"DeepSeek Harness")) ??
                    DesktopHarness(Path.Combine(programs,"DeepSeek Harness")) ??
                    DesktopHarness(Path.Combine(local,@"Programs\DeepSeek Harness"));
                if (binary!=null) return binary;
            }
            if (id=="claude")
            {
                var dir=Installed(ClaudeKey,"Claude Code") ?? Path.Combine(local,@"Microsoft\WinGet\Packages",ClaudeKey);
                var binary=Native(Path.Combine(dir,"claude.exe"),"Claude Code") ??
                    Native(Path.Combine(home,@".local\bin\claude.exe"),"Claude Code");
                if (binary!=null) return binary;
            }
            var nodeDir=Try(()=>Local(Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Node.js","InstallPath",null) as string,true))
                ?? Path.Combine(programs,"nodejs");
            foreach (var modules in new[]{Path.Combine(roaming,@"npm\node_modules"),Path.Combine(nodeDir,"node_modules")})
            {
                AgentBinary binary;
                if (id=="codex") binary=CodexNpm(modules);
                else if (id=="claude") binary=Native(Path.Combine(modules,@"@anthropic-ai\claude-code\claude.exe"),"Claude Code")
                    ?? Try(()=>NodeScript(modules,@"@anthropic-ai\claude-code",id,nodeDir));
                else binary=Try(()=>NodeScript(modules,@"@deepseek-ai\dsh",id,nodeDir));
                if (binary!=null) return binary;
            }
            if (id=="codex")
                return Try(()=>CodexDesktop(local)) ?? Native(Path.Combine(local,@"Microsoft\WinGet\Packages",CodexKey,"codex.exe"));
            return null;
        }
    }
}
