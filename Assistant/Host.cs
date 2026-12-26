using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Threading;
using AxisVM;
using AxisVM_plugin.Core;

namespace Nextra.Assistant
{
    /// <summary>
    /// The AxisVM this session works on. AxisVM is reached through the object an add-on publishes inside it, so it is always
    /// one that is open already; none is ever started. One open AxisVM is used as it is; with several the caller has to say
    /// which, and a chosen one that closes is an error, never another one. All calls run on one thread, with a time limit.
    /// </summary>
    public sealed class Host
    {
        public sealed class Instance
        {
            public int Pid; public object Entry; public string File = "", Error = "";
            /// <summary>The toolbox's own add-on is loaded: tools run inside AxisVM, a thousand times faster than from here (every object AxisVM hands to another program takes it about 10 ms).</summary>
            public bool Inside;
            public object Ask(string method, params object[] a) { return Entry.GetType().InvokeMember(method, BindingFlags.InvokeMethod, null, Entry, a); }
        }

        private string bound = Environment.GetEnvironmentVariable("NEXTRA_AXISVM") ?? ""; private int pid;

        // ---- which one

        [DllImport("ole32.dll")] private static extern int GetRunningObjectTable(int reserved, out IRunningObjectTable rot);
        [DllImport("ole32.dll")] private static extern int CreateBindCtx(int reserved, out IBindCtx ctx);

        public static readonly string[] Names = { "!NextraToolbox.Host.", "!NextraAxisVM.Host." };

        public static List<Instance> Open()
        {
            Dictionary<int, Instance> found = new Dictionary<int, Instance>(); IRunningObjectTable rot; IBindCtx ctx; IEnumMoniker all;
            if (GetRunningObjectTable(0, out rot) != 0 || CreateBindCtx(0, out ctx) != 0) return new List<Instance>();
            rot.EnumRunning(out all); IMoniker[] one = new IMoniker[1];
            while (all.Next(1, one, IntPtr.Zero) == 0)
            {
                string name; int id; try { one[0].GetDisplayName(ctx, null, out name); } catch { continue; }
                string start = Names.FirstOrDefault(n => name.StartsWith(n, StringComparison.OrdinalIgnoreCase));
                if (start == null || !int.TryParse(name.Substring(start.Length), out id) || (found.ContainsKey(id) && start != Names[0])) continue;
                try { if (Process.GetProcessById(id).HasExited) continue; } catch { continue; }
                object o; try { if (rot.GetObject(one[0], out o) != 0) continue; } catch { continue; }
                found[id] = new Instance { Pid = id, Entry = o, Inside = start == Names[0] && Environment.GetEnvironmentVariable("NEXTRA_OUTSIDE") != "1" };   // the checks test this build, not the installed add-on
            }
            return found.Values.OrderBy(i => i.Pid).ToList();
        }

        private static IAxisVMApplication Connect(Instance i)
        {
            IAxisVMApplication a = (IAxisVMApplication)i.Ask("GetApplication");
            if (a == null || a.Loaded != ELongBoolean.lbTrue) throw new Problem("AxisVM (process " + i.Pid + ") is still starting. Try again in a moment.");
            return a;
        }

        /// <summary>The process AxisVM runs in: this one for the add-on, the chosen one for the server.</summary>
        public static int PidOf(IAxisVMApplication a) { return current > 0 ? current : Process.GetCurrentProcess().Id; }
        private static int current;

        public static string FileOf(IAxisVMApplication a) { try { return a.Models.Count > 0 ? a.Models.Item[1].FileName ?? "" : ""; } catch { return ""; } }

        private static void Describe(Instance i) { try { i.File = i.Inside ? (string)i.Ask("File") : FileOf(Connect(i)); } catch (Exception ex) { i.Error = Words(ex); } }

        private static List<Instance> Described()
        {
            List<Instance> all = Open(); foreach (Instance i in all) Describe(i);
            return all;
        }
        private static string Line(Instance i) { return "process " + i.Pid + ": " + (i.Error.Length > 0 ? i.Error : i.File.Length > 0 ? i.File : "(not saved yet)"); }

        /// <summary>Runs a tool on the chosen AxisVM; <paramref name="which"/> is a process number or a part of the file name, and stays chosen.</summary>
        public string Run(Tool t, JsonValue args, string which)
        {
            Dictionary<string, JsonValue> given = Registry.Allow(t, args);
            if (t.Offline && given.ContainsKey("file")) return Registry.Run(t, given, () => Connect(Choose(which)));
            Instance i = Choose(which);
            if (!i.Inside) return Registry.Run(t, given, () => Connect(i));
            string answer = null;
            for (DateTime end = DateTime.Now.AddSeconds(30); ;)
            {
                answer = (string)i.Ask("Run", t.Name, args == null ? "{}" : args.ToLine());
                if (!answer.StartsWith("*")) break;   // another assistant's call is running there
                if (DateTime.Now > end) throw new Problem("AxisVM is still running " + answer.Substring(1) + " for another assistant. Try again in a moment.");
                Thread.Sleep(300);
            }
            if (answer.StartsWith("+")) return answer.Substring(1);
            string version = (string)i.Ask("Version");
            throw new Problem(answer.Substring(1) + (version != Toolbox.Version ? " (AxisVM runs toolbox " + version + " and this server is " + Toolbox.Version + ": install the newest toolbox and start AxisVM again.)" : ""));
        }

        private Instance Choose(string which)
        {
            if (!string.IsNullOrWhiteSpace(which)) { string w = which.Trim(); if (w != bound) { bound = w; pid = 0; } }
            List<Instance> all = Open();
            if (all.Count == 0)
                throw new Problem(Process.GetProcesses().Any(p => p.ProcessName.StartsWith("AxisVM", StringComparison.OrdinalIgnoreCase))
                    ? "AxisVM is open but cannot be reached: none of the toolbox add-ons is loaded in it. Install the toolbox (Install-Addons.bat) and start AxisVM again."
                    : "AxisVM is not open. Ask the person to open the model in AxisVM.");
            if (pid > 0)
            {
                Instance same = all.FirstOrDefault(i => i.Pid == pid);
                if (same != null) return same;
                pid = 0; throw new Problem("The AxisVM of this session has closed. Open now: " + string.Join("; ", Described().Select(Line)) + ". Say which one with \"axisvm\".");
            }
            Instance pick; int number;
            if (bound.Length > 0)
            {
                foreach (Instance i in all) Describe(i);
                List<Instance> fit = int.TryParse(bound, out number) ? all.Where(i => i.Pid == number).ToList() : all.Where(i => i.File.IndexOf(bound, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
                if (fit.Count != 1) throw new Problem((fit.Count == 0 ? "No open AxisVM fits \"" : "More than one AxisVM fits \"") + bound + "\". Open now: " + string.Join("; ", all.Select(Line)) + ".");
                pick = fit[0];
            }
            else if (all.Count == 1) pick = all[0];
            else throw new Problem("Several AxisVMs are open: " + string.Join("; ", Described().Select(Line)) + ". Say which one with \"axisvm\" (the process number or a part of the file name).");
            pid = current = pick.Pid; return pick;
        }

        // ---- one thread for AxisVM

        private readonly BlockingCollection<Action> work = new BlockingCollection<Action>();
        private volatile string busy; private DateTime since;

        public Host()
        {
            Thread t = new Thread(() => { Filter.Register(); foreach (Action a in work.GetConsumingEnumerable()) a(); }) { IsBackground = true, Name = "AxisVM" };
            t.SetApartmentState(ApartmentState.STA); t.Start();
        }

        /// <summary>null when AxisVM is free for a new call.</summary>
        public string Busy { get { string b = busy; return b == null ? null : b + ", for " + (int)(DateTime.Now - since).TotalSeconds + " s"; } }

        private readonly object turn = new object();

        /// <summary>
        /// Runs on the AxisVM thread. Calls sent at the same time wait for their turn, up to 30 s. After the time limit the
        /// caller gets an answer; the call itself goes on.
        /// </summary>
        public string Do(string what, int seconds, Func<string> f)
        {
            string answer = null, b; Exception error = null; ManualResetEventSlim done = new ManualResetEventSlim();
            for (DateTime end = DateTime.Now.AddSeconds(30); ;)
            {
                lock (turn) { b = Busy; if (b == null) { since = DateTime.Now; busy = what; break; } }
                if (DateTime.Now > end) break;
                Thread.Sleep(50);
            }
            if (b != null) throw new Problem("AxisVM is still working on the last call (" + b + "). Look at AxisVM: a window there may wait for an answer. Try again later; axt_status always answers.");
            work.Add(() => { try { answer = f(); } catch (Exception ex) { error = ex; } finally { busy = null; done.Set(); } });
            if (!done.Wait(seconds * 1000)) throw new Problem(what + " is not finished after " + seconds + " s and goes on in AxisVM. Do not repeat it. AxisVM may show a window that waits for an answer; axt_status says when it is free.");
            if (error != null) throw error is Problem ? error : new Problem(Words(error));
            return answer;
        }

        public static string Words(Exception ex)
        {
            while (ex is TargetInvocationException && ex.InnerException != null) ex = ex.InnerException;
            uint hr = ex is COMException ? (uint)((COMException)ex).ErrorCode : 0;
            if (hr == 0x80010001 || hr == 0x8001010A) return "AxisVM is busy or has a window open that waits for an answer. Close that window in AxisVM and try again.";
            if (hr == 0x800706BA || hr == 0x800706BE || hr == 0x80010108) return "The connection with AxisVM was lost; it has closed or stopped. Look at AxisVM before trying again.";
            return ex.Message;
        }

        /// <summary>AxisVM refuses calls while it is busy: try again for 20 s, then say so.</summary>
        [ComVisible(true)]
        private sealed class Filter : Filter.IMessageFilter
        {
            [ComImport, Guid("00000016-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
            internal interface IMessageFilter
            {
                [PreserveSig] int HandleInComingCall(int type, IntPtr caller, int ticks, IntPtr info);
                [PreserveSig] int RetryRejectedCall(IntPtr callee, int ticks, int rejectType);
                [PreserveSig] int MessagePending(IntPtr callee, int ticks, int pendingType);
            }
            [DllImport("ole32.dll")] private static extern int CoRegisterMessageFilter(IMessageFilter f, out IMessageFilter old);
            private static Filter kept;
            public static void Register() { IMessageFilter old; CoRegisterMessageFilter(kept = new Filter(), out old); }
            int IMessageFilter.HandleInComingCall(int type, IntPtr caller, int ticks, IntPtr info) { return 0; }
            int IMessageFilter.RetryRejectedCall(IntPtr callee, int ticks, int rejectType) { return ticks < 20000 ? 250 : -1; }
            int IMessageFilter.MessagePending(IntPtr callee, int ticks, int pendingType) { return 2; }
        }
    }

    /// <summary>The numbers AxisVM shows, for every sort of thing the tools take.</summary>
    internal static class Model3
    {
        public static int Count(IAxisVMModel m, string of)
        {
            switch (of)
            {
                case "lines": return m.Lines.Count; case "members": return m.Members.Count; case "nodes": return m.Nodes.Count;
                case "panels": return m.LoadPanels.Count; case "domains": return m.Domains.Count; case "supports": return m.NodalSupports.Count;
            }
            throw new ArgumentException(of);
        }

        public static List<int> Selected(IAxisVMModel m, string of)
        {
            Array a = null;
            switch (of)
            {
                case "lines": return AxisVM_plugin.Functions.SectionModifierFunction.SelectedLines(m);   // with the lines of selected members
                case "members": m.Members.GetSelectedItemIds(out a); break;
                case "nodes": m.Nodes.GetSelectedItemIds(out a); break;
                case "domains": m.Domains.GetSelectedItemIds(out a); break;
                case "supports": m.NodalSupports.GetSelectedItemIds(out a); break;
                case "panels": return Enumerable.Range(1, m.LoadPanels.Count).Where(i => m.LoadPanels.get_Selected(i) == ELongBoolean.lbTrue).ToList();
            }
            return a == null ? new List<int>() : a.Cast<object>().Select(Convert.ToInt32).ToList();
        }

        public static void Select(IAxisVMModel m, string of, int id)
        {
            ELongBoolean yes = ELongBoolean.lbTrue;
            switch (of)
            {
                case "lines": m.Lines.set_Selected(id, yes); break; case "members": m.Members.set_Selected(id, yes); break; case "nodes": m.Nodes.set_Selected(id, yes); break;
                case "panels": m.LoadPanels.set_Selected(id, yes); break; case "domains": m.Domains.set_Selected(id, yes); break; case "supports": m.NodalSupports.set_Selected(id, yes); break;
            }
        }
    }
}
