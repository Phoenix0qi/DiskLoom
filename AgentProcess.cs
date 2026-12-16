using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace DirectoryAtlas
{
    internal sealed class AgentResult
    {
        public int ExitCode;
        public string Output, Error;
    }

    // The caller resolves a trusted executable and supplies fixed switches. All
    // user input, including multi-line questions, goes only to the child's stdin.
    internal static class AgentProcess
    {
        const int MaxStdout = 8 * 1024 * 1024;
        const int MaxStderr = 1024 * 1024;
        static readonly Encoding Utf8 = new UTF8Encoding(false);

        internal static AgentResult Run(string exe, string arguments, string input,
            string workDir, int timeoutMs, CancellationToken token, bool electron = false)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                if (timeoutMs <= 0 || !Absolute(exe) || !Absolute(workDir)
                    || !String.Equals(Path.GetExtension(exe), ".exe", StringComparison.OrdinalIgnoreCase)
                    || !File.Exists(exe) || !Directory.Exists(workDir)
                    || (arguments ?? "").IndexOf('\0') >= 0)
                    throw new RunError("找不到可用的本机智能体程序或工作目录，请重新检测。");

                var clock = Stopwatch.StartNew();
                using (var job = CreateJobObjectW(IntPtr.Zero, null))
                using (var stdin = new Pipe(true))
                using (var stdout = new Pipe(false))
                using (var stderr = new Pipe(false))
                {
                    // A fresh, unnamed job owns this request only. Even a crash of
                    // the GUI closes its handle and terminates the whole job.
                    var limits = new Limits();
                    limits.basic.limitFlags = 0x2000; // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
                    if (job.IsInvalid || !SetInformationJobObject(job, 9, ref limits, Marshal.SizeOf(limits)))
                        throw new RunError("无法创建独立的进程组，本次未启动智能体。");

                    var proc = Start(Path.GetFullPath(exe), arguments ?? "", Path.GetFullPath(workDir),
                                     electron, stdin, stdout, stderr);
                    bool assigned = false, exited = false;
                    Task<bool> write = null;
                    Task<string> read = null, errors = null;
                    try
                    {
                        // The child has not run a single instruction. Assigning
                        // before ResumeThread prevents an untracked child process.
                        if (!AssignProcessToJobObject(job, proc.process))
                            throw new RunError("无法管理智能体的子进程，本次已停止。");
                        assigned = true;
                        stdin.Child.Dispose(); stdout.Child.Dispose(); stderr.Child.Dispose();
                        token.ThrowIfCancellationRequested();
                        if (ResumeThread(proc.thread) == UInt32.MaxValue)
                            throw new RunError("本机智能体未能启动，请重新检测。");

                        read = Worker(() => Read(stdout.Parent, MaxStdout));
                        errors = Worker(() => Read(stderr.Parent, MaxStderr));
                        write = Worker(() => Write(stdin.Parent, input));

                        for (;;)
                        {
                            token.ThrowIfCancellationRequested();
                            if ((read.IsCompleted && read.Result == null) || (errors.IsCompleted && errors.Result == null))
                                throw new RunError("智能体输出过长或读取失败，请缩小范围后重试。");
                            int left = (int)Math.Min(40L, timeoutMs - clock.ElapsedMilliseconds);
                            if (left <= 0) throw new RunError("等待智能体响应超时，已停止本次请求。");
                            uint wait = WaitForSingleObject(proc.process, (uint)left);
                            if (wait == 0) { exited = true; break; }
                            if (wait != 258) throw new RunError("无法读取智能体进程状态，已停止请求。");
                        }
                        int exitCode;
                        if (!GetExitCodeProcess(proc.process, out exitCode))
                            throw new RunError("无法读取智能体退出状态。");
                        // Some CLIs leave a helper holding inherited pipe handles.
                        // Close the job before waiting for the final pipe bytes.
                        job.Dispose();
                        Join(write, read, errors);
                        token.ThrowIfCancellationRequested();
                        if (read.Result == null || errors.Result == null)
                            throw new RunError("智能体输出过长或读取失败，请缩小范围后重试。");
                        if (exitCode == 0 && !write.Result)
                            throw new RunError("问题未能完整传送，请重试。");
                        return new AgentResult { ExitCode = exitCode, Output = read.Result, Error = errors.Result };
                    }
                    finally
                    {
                        if (!exited)
                        {
                            if (assigned) job.Dispose();
                            else TerminateProcess(proc.process, 1);
                            WaitForSingleObject(proc.process, 1000);
                        }
                        CloseHandle(proc.thread);
                        CloseHandle(proc.process);
                    }
                }
            }
            catch (OperationCanceledException) { throw; }
            catch (RunError) { throw; }
            // Native messages, working directories and stderr may contain private data.
            catch (Exception) { throw new IOException("无法启动或读取本机智能体，请确认安装和权限后重新检测。"); }
        }

        sealed class RunError : IOException
        {
            internal RunError(string message) : base(message) { }
        }

        static bool Absolute(string path)
        {
            return !String.IsNullOrEmpty(path) && path.Length >= 3 && path[1] == ':'
                && (path[2] == '\\' || path[2] == '/') && path.IndexOf('"') < 0 && path.IndexOf('\0') < 0;
        }

        static Task<T> Worker<T>(Func<T> action)
        {
            return Task.Factory.StartNew(action, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        }

        static void Join(params Task[] jobs)
        {
            if (!Task.WaitAll(jobs, 1500)) throw new RunError("智能体未能关闭输出流，请重试。");
        }

        static string Read(SafeFileHandle handle, int limit)
        {
            try
            {
                using (var stream = new FileStream(handle, FileAccess.Read, 8192, false))
                using (var data = new MemoryStream())
                {
                    var buffer = new byte[8192];
                    int count;
                    while ((count = stream.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        if (data.Length + count > limit) return null;
                        data.Write(buffer, 0, count);
                    }
                    return Utf8.GetString(data.GetBuffer(), 0, (int)data.Length);
                }
            }
            catch (Exception) { return null; }
        }

        static bool Write(SafeFileHandle handle, string input)
        {
            try
            {
                using (var stream = new FileStream(handle, FileAccess.Write, 8192, false))
                {
                    if (!String.IsNullOrEmpty(input))
                    {
                        byte[] bytes = Utf8.GetBytes(input);
                        stream.Write(bytes, 0, bytes.Length);
                    }
                }
                return true;
            }
            catch (Exception) { return false; }
        }

        static string EnvironmentBlock(bool electron)
        {
            var items = new SortedDictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            foreach (DictionaryEntry item in Environment.GetEnvironmentVariables())
            {
                var key = (string)item.Key;
                if (key.Length == 0 || key[0] == '=') continue;
                items[key] = (string)item.Value;
            }
            // Keep the user's login and config locations. Discard inherited
            // session ids, IDE communication channels and injected node flags.
            foreach (var key in new[] {
                "CODEX_THREAD_ID", "CODEX_SESSION_ID", "CODEX_TOOL_CALL_ID", "CODEX_APP_TOOLS_PIPE_PATH",
                "CODEX_APP_RUNTIME_CLI_PATH", "CODEX_INTERNAL_ORIGINATOR_OVERRIDE", "CODEX_SHELL", "CODEX_CI",
                "CLAUDECODE", "CLAUDE_CODE_ENTRYPOINT", "CLAUDE_CODE_SESSION_ID", "DSH_SESSION_ID",
                "ELECTRON_RUN_AS_NODE", "NODE_OPTIONS", "NODE_PATH"
            }) items.Remove(key);
            items["DSH_TELEMETRY_DISABLED"] = "1";
            items["CLAUDE_CODE_DISABLE_NONESSENTIAL_TRAFFIC"] = "1";
            if (electron) items["ELECTRON_RUN_AS_NODE"] = "1";
            var block = new StringBuilder();
            foreach (var pair in items) block.Append(pair.Key).Append('=').Append(pair.Value).Append('\0');
            return block.Append('\0').ToString();
        }

        sealed class Pipe : IDisposable
        {
            internal readonly SafeFileHandle Parent, Child;
            internal Pipe(bool toChild)
            {
                SafeFileHandle reader, writer;
                var attrs = new Security { length = Marshal.SizeOf(typeof(Security)), inherit = 1 };
                if (!CreatePipe(out reader, out writer, ref attrs, 8192)) throw new IOException();
                Parent = toChild ? writer : reader;
                Child = toChild ? reader : writer;
                if (!SetHandleInformation(Parent, 1, 0)) { Dispose(); throw new IOException(); }
            }
            public void Dispose() { Child.Dispose(); Parent.Dispose(); }
        }

        static ProcessInfo Start(string exe, string args, string directory, bool electron, Pipe input, Pipe output, Pipe errors)
        {
            var si = new StartupEx();
            si.startup.cb = Marshal.SizeOf(si);
            si.startup.flags = 0x101; // STARTF_USESHOWWINDOW (SW_HIDE) | STARTF_USESTDHANDLES
            si.startup.stdin = input.Child.DangerousGetHandle();
            si.startup.stdout = output.Child.DangerousGetHandle();
            si.startup.stderr = errors.Child.DangerousGetHandle();
            // Inherit exactly these handles, even with concurrent probes.
            IntPtr size = IntPtr.Zero, handles = IntPtr.Zero, env = IntPtr.Zero;
            bool initialized = false;
            try
            {
                InitializeProcThreadAttributeList(IntPtr.Zero, 1, 0, ref size);
                si.attributes = Marshal.AllocHGlobal(size);
                initialized = InitializeProcThreadAttributeList(si.attributes, 1, 0, ref size);
                if (!initialized) throw new IOException();
                handles = Marshal.AllocHGlobal(IntPtr.Size * 3);
                Marshal.Copy(new[] {si.startup.stdin, si.startup.stdout, si.startup.stderr}, 0, handles, 3);
                if (!UpdateProcThreadAttribute(si.attributes, 0, new IntPtr(0x20002), handles,
                                               new IntPtr(IntPtr.Size * 3), IntPtr.Zero, IntPtr.Zero))
                    throw new IOException();
                env = Marshal.StringToHGlobalUni(EnvironmentBlock(electron));
                var command = new StringBuilder("\"" + exe + "\" " + args);
                ProcessInfo proc;
                // NO_WINDOW | EXTENDED_STARTUPINFO_PRESENT | UNICODE_ENVIRONMENT | SUSPENDED
                if (!CreateProcessW(exe, command, IntPtr.Zero, IntPtr.Zero, true, 0x08080404,
                                    env, directory, ref si, out proc))
                    throw new IOException();
                return proc;
            }
            finally
            {
                if (initialized) DeleteProcThreadAttributeList(si.attributes);
                Marshal.FreeHGlobal(si.attributes);
                Marshal.FreeHGlobal(handles);
                Marshal.FreeHGlobal(env);
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Security { internal int length; internal IntPtr descriptor; internal int inherit; }
        [StructLayout(LayoutKind.Sequential)]
        struct BasicLimits
        {
            internal long perProcessTime, perJobTime;
            internal uint limitFlags;
            internal UIntPtr minWorkingSet, maxWorkingSet;
            internal uint activeProcessLimit;
            internal UIntPtr affinity;
            internal uint priorityClass, schedulingClass;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct Limits
        {
            internal BasicLimits basic;
            internal ulong readOperations, writeOperations, otherOperations, readBytes, writeBytes, otherBytes;
            internal UIntPtr processMemory, jobMemory, peakProcessMemory, peakJobMemory;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct Startup
        {
            internal int cb;
            internal IntPtr reserved, desktop, title;
            internal int x, y, width, height, charsX, charsY, fill, flags;
            internal short showWindow, reservedSize;
            internal IntPtr reservedBytes, stdin, stdout, stderr;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct StartupEx { internal Startup startup; internal IntPtr attributes; }
        [StructLayout(LayoutKind.Sequential)]
        struct ProcessInfo { internal IntPtr process, thread; internal int pid, tid; }

        const string Kernel = "kernel32.dll";
        [DllImport(Kernel)] static extern bool CreatePipe(out SafeFileHandle read, out SafeFileHandle write, ref Security attrs, uint size);
        [DllImport(Kernel)] static extern bool SetHandleInformation(SafeFileHandle h, uint mask, uint flags);
        [DllImport(Kernel)] static extern SafeFileHandle CreateJobObjectW(IntPtr securityAttributes, string name);
        [DllImport(Kernel)] static extern bool SetInformationJobObject(SafeFileHandle job, int info, ref Limits limits, int length);
        [DllImport(Kernel)] static extern bool AssignProcessToJobObject(SafeFileHandle job, IntPtr process);
        [DllImport(Kernel)] static extern bool InitializeProcThreadAttributeList(IntPtr list, int count, uint flags, ref IntPtr size);
        [DllImport(Kernel)] static extern bool UpdateProcThreadAttribute(IntPtr list, uint flags, IntPtr name, IntPtr value, IntPtr size, IntPtr previous, IntPtr returned);
        [DllImport(Kernel)] static extern void DeleteProcThreadAttributeList(IntPtr list);
        [DllImport(Kernel, CharSet=CharSet.Unicode, ExactSpelling=true)]
        static extern bool CreateProcessW(string exe, StringBuilder command, IntPtr procSecurity, IntPtr threadSecurity,
                                          bool inherit, uint flags, IntPtr environment, string directory, ref StartupEx si, out ProcessInfo process);
        [DllImport(Kernel)] static extern uint ResumeThread(IntPtr thread);
        [DllImport(Kernel)] static extern bool TerminateProcess(IntPtr process, uint exitCode);
        [DllImport(Kernel)] static extern uint WaitForSingleObject(IntPtr process, uint ms);
        [DllImport(Kernel)] static extern bool GetExitCodeProcess(IntPtr process, out int code);
        [DllImport(Kernel)] static extern bool CloseHandle(IntPtr handle);
    }
}
