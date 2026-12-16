using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

namespace DirectoryAtlas
{
    // Build with build.ps1 -TestSource <this file>. Optionally pass --require-all
    // on a machine that has all three CLIs. This test never starts an agent.
    internal static class Verification
    {
        static void Check(bool condition,string message)
        {
            if (!condition) throw new Exception(message);
            Console.WriteLine("OK " + message);
        }

        static string Describe(AgentBinary b)
        {
            return b==null ? null : b.Exe + "|" + b.Prefix + "|" + b.Electron;
        }

        public static int Main(string[] args)
        {
            string previous=Environment.CurrentDirectory, path=Environment.GetEnvironmentVariable("PATH");
            try
            {
                var ids=new[] { "codex","claude","dsh" };
                bool all=args.Contains("--require-all");
                var known=ids.ToDictionary(n=>n,n=>AgentLocator.Find(n));
                foreach (var id in ids)
                {
                    var b=known[id];
                    if (b==null && !all) { Console.WriteLine("Not installed: "+id); continue; }
                    Check(b!=null && File.Exists(b.Exe) && Path.IsPathRooted(b.Exe) &&
                        Path.GetExtension(b.Exe).Equals(".exe",StringComparison.OrdinalIgnoreCase),id+" executable");
                    Check(b.Prefix!=null && (b.Prefix=="" || (b.Prefix.EndsWith("\" ") &&
                        b.Prefix.Count(c=>c=='"')==2 && b.Prefix.IndexOfAny(new[]{'\r','\n'})<0)),id+" quoted prefix");
                    if (b.Electron)
                    {
                        Check(id=="dsh" && Path.GetFileName(b.Exe)=="DeepSeek Harness.exe" &&
                            b.Prefix.StartsWith("--expose-internals \"",StringComparison.Ordinal) &&
                            b.Prefix.Contains(@"\app.asar\dsh\node_modules\@deepseek-ai\dsh-desktop-host\lib\cli.js"),
                            "desktop harness entry point");
                    }
                    else if (b.Prefix!="") Check(Path.GetFileName(b.Exe)=="node.exe" &&
                        File.Exists(b.Prefix.Trim().Trim('"')),"installed Node launcher");
                    else Check(Path.GetFileName(b.Exe).Equals(id+".exe",StringComparison.OrdinalIgnoreCase),id+" native launcher");
                }
                Check(new[]{null,"","codex.exe",@"..\claude","dsh.cmd","powershell","node","dsh -p"}.All(n=>AgentLocator.Find(n)==null),
                    "unrecognized names rejected");
                var method=typeof(AgentLocator).GetMethod("Native",BindingFlags.Static|BindingFlags.NonPublic);
                Check(new[]{@"C:codex.exe",@".\codex.exe",@"\\example.invalid\share\claude.exe",@"C:\Tools\bad.exe:stream",
                    @"C:\Windows\System32\..\System32\cmd.exe",@"\dsh.exe"}.All(s=>method.Invoke(null,new object[]{s,null})==null),
                    "relative paths, UNC paths, streams and traversal rejected");
                Environment.CurrentDirectory=Path.GetTempPath();
                Environment.SetEnvironmentVariable("PATH",Environment.CurrentDirectory+";.;");
                foreach (var id in ids)
                    Check(Describe(known[id])==Describe(AgentLocator.Find(id)),id+" independent of PATH and working folder");
                return 0;
            }
            catch (Exception e) { Console.Error.WriteLine(e); return 1; }
            finally
            {
                Environment.CurrentDirectory=previous;
                Environment.SetEnvironmentVariable("PATH",path);
            }
        }
    }
}
