using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Windows.Forms;
using AxisVM;
using AxisVM_plugin.Core;
using AxisVMDotNetAddonPluginInterface_v1_0;
using Nextra.Assistant;
using Nextra.Ui;

namespace Nextra.Assistant
{
    /// <summary>
    /// What the server program finds in the running object table as "!NextraToolbox.Host.(process)". It runs the tools inside
    /// AxisVM, on AxisVM's own thread, as a button would. Only programs of the same user on this computer can reach it.
    /// </summary>
    [ComVisible(true)]
    [ClassInterface(ClassInterfaceType.AutoDispatch)]
    public class ToolboxHost
    {
        internal IAxisVMApplication App; internal Control Ui; internal IntPtr Main;
        [DllImport("user32.dll")] private static extern bool IsWindowEnabled(IntPtr h);

        public string Version() { return Toolbox.Version; }
        public string File() { return OnAxisVM(() => Host.FileOf(App)); }
        [return: MarshalAs(UnmanagedType.IUnknown)] public object GetApplication() { return App; }

        private string running;

        /// <summary>"+" and the answer, "-" and what is wrong, or "*" and the tool that is still running. Never throws to the other program.</summary>
        public string Run(string tool, string args)
        {
            try
            {
                return OnAxisVM(() =>
                {
                    // A tool lets AxisVM handle its messages now and then, and another program's call can come in there.
                    if (running != null) return "*" + running;
                    if (Main != IntPtr.Zero && !IsWindowEnabled(Main)) return "-AxisVM has a window open that waits for an answer. Close it in AxisVM and try again.";
                    running = tool;
                    try { Tool t = Registry.Find(tool); StartWindow.Close(); return "+" + Registry.Run(t, Registry.Check(t, JsonValue.Parse(args)), () => App); }
                    catch (Exception ex) { return "-" + Host.Words(ex); }
                    finally { running = null; }
                });
            }
            catch (Exception ex) { return "-" + Host.Words(ex); }
        }

        private T OnAxisVM<T>(Func<T> f) { return Ui.InvokeRequired ? (T)Ui.Invoke(f) : f(); }
    }

    /// <summary>
    /// AxisVM (X8 and 2027) shows "List index out of bounds" and waits for an answer when a model is undone or saved while its "Welcome" window
    /// is still open. So it is closed, as with its X, before a tool runs.
    /// </summary>
    internal static class StartWindow
    {
        private delegate bool Each(IntPtr h, IntPtr l);
        [DllImport("user32.dll")] private static extern bool EnumThreadWindows(uint thread, Each e, IntPtr l);
        [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr h, System.Text.StringBuilder s, int n);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr h, uint m, IntPtr w, IntPtr l);

        /// <summary>On AxisVM's own thread.</summary>
        internal static void Close()
        {
            IntPtr found = IntPtr.Zero;
            EnumThreadWindows(GetCurrentThreadId(), delegate(IntPtr h, IntPtr l)
            {
                System.Text.StringBuilder c = new System.Text.StringBuilder(64); GetClassName(h, c, 64);
                if (c.ToString() == "TfrmWelcome" && IsWindowVisible(h)) found = h;
                return found == IntPtr.Zero;
            }, IntPtr.Zero);
            if (found != IntPtr.Zero) SendMessage(found, 0x0010, IntPtr.Zero, IntPtr.Zero);
        }
    }
}

namespace AxisVM_plugin.Addons
{
    /// <summary>Makes this AxisVM reachable for assistants (Claude, ChatGPT and others). No toolbar button; the menu item shows how to connect.</summary>
    public class AssistantAddon : IAxisVMDotNetAddonPluginInterface_v1_0
    {
        static AssistantAddon() { AxisVM_plugin.Core.AxisVMLibrary.UseTheRunningOne(); }

        [DllImport("ole32.dll")] private static extern int GetRunningObjectTable(int reserved, out IRunningObjectTable rot);
        [DllImport("ole32.dll")] private static extern int CreateItemMoniker([MarshalAs(UnmanagedType.LPWStr)] string delimiter, [MarshalAs(UnmanagedType.LPWStr)] string item, out IMoniker m);
        private static ToolboxHost host; private static int cookie; private static string problem = "";

        public int Version { get { return 1; } }
        public int SubVersion { get { return 0; } }
        public int AxisVMMainFormHandle { get; set; }
        public int AxisVMApplicationHandle { get; set; }
        public string Plugin_MenuItemText { get { return "N. Assistant link   (WIP)"; } }
        public string Plugin_GetTranslatedMenuItemText(int PrgLang) { return Plugin_MenuItemText; }
        public int Plugin_IsMenuItemEnabled(object iAxisVMApp) { return 1; }
        public int Plugin_IsMenuItemVisible(object iAxisVMApp) { return 1; }
        public int Plugin_IsModalWindow { get { return 0; } }
        public void Plugin_Init(object iAxisVMApp) { Publish(iAxisVMApp); }
        public void Plugin_Deinit(object iAxisVMApp) { Revoke(); }
        public int Plugin_Execute(object iAxisVMApp)
        {
            Publish(iAxisVMApp);
            using (AssistantForm f = new AssistantForm(cookie != 0, problem)) f.ShowDialog();
            return 1;
        }

        public string Addon_HintText { get { return "Assistant link: Claude, ChatGPT and other assistants on this model"; } }
        public string Addon_GetTranslatedHintText(int PrgLang) { return Plugin_MenuItemText; }
        public int Addon_IsItemEnabled(object iAxisVMApp) { return 1; }
        public int Addon_IsItemVisible(object iAxisVMApp) { return 0; }
        public int Addon_IsModalWindow { get { return 0; } }
        public byte[] Addon_IconBitmap { get { return AddonIcons.Assistant(24); } }
        public int Addon_IconBitmapTransparentColor { get { return ColorTranslator.ToWin32(Color.Magenta); } }
        public int Addon_ButtonPlaceFormId { get { return 0; } }
        public int Addon_ButtonPlaceToolbarId { get { return 4; } }
        public int Addon_FormHandle { get; set; }
        public void Addon_Init(object iAxisVMApp) { Publish(iAxisVMApp); }
        public void Addon_Deinit(object iAxisVMApp) { Revoke(); }
        public int Addon_Execute(object iAxisVMApp) { return Plugin_Execute(iAxisVMApp); }

        /// <summary>AxisVM calls this while it starts, on its own thread. Never throws: a problem here must not stop AxisVM.</summary>
        private void Publish(object app)
        {
            try
            {
                if (app == null) return;
                if (host == null) { Control ui = new Control(); ui.CreateControl(); IntPtr made = ui.Handle; host = new ToolboxHost { Ui = ui }; }
                host.App = (IAxisVMApplication)app; if (AxisVMMainFormHandle != 0) host.Main = new IntPtr(AxisVMMainFormHandle);
                if (cookie != 0) return;
                IRunningObjectTable rot; IMoniker name;
                Marshal.ThrowExceptionForHR(GetRunningObjectTable(0, out rot)); Marshal.ThrowExceptionForHR(CreateItemMoniker("!", Host.Names[0].Substring(1) + Process.GetCurrentProcess().Id, out name));
                cookie = rot.Register(1, host, name);   // 1: stays registered when the first program lets go of it
                problem = "";
            }
            catch (Exception ex) { problem = ex.Message; }
        }
        private static void Revoke()
        {
            try { IRunningObjectTable rot; if (cookie != 0 && GetRunningObjectTable(0, out rot) == 0) rot.Revoke(cookie); } catch { }
            cookie = 0;
        }
    }

    /// <summary>Is it connected, and how to add the tools to an assistant.</summary>
    internal sealed class AssistantForm : KitForm
    {
        public AssistantForm(bool ok, string problem, bool? installed = null) : base(ModelScene.Icon("Assistant"), "Assistant link", "Let Claude, ChatGPT or another assistant use the toolbox on this model.", 560, 0)
        {
            string exe = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"NextraToolbox\assistant\nextra-axisvm-toolbox.exe"); bool there = installed ?? System.IO.File.Exists(exe);
            Main.Put(ok ? new Notice("This AxisVM can be reached (process " + Process.GetCurrentProcess().Id + ").", Tone.Good) : new Notice("This AxisVM cannot be reached: " + problem, Tone.Bad));
            if (!there) Main.Put(new Notice("The server program is not installed yet. Run the toolbox installer.", Tone.Warn));
            Card c = Step("Add it to your assistant", "Once for each program. Start that program again afterwards.");
            Copy(c, "Claude Code", "claude mcp add --scope user nextra-axisvm-toolbox -- \"" + exe + "\" mcp");
            Copy(c, "Claude Desktop and others (JSON)", "{ \"mcpServers\": { \"nextra-axisvm-toolbox\": { \"command\": \"" + exe.Replace("\\", "\\\\") + "\", \"args\": [\"mcp\"] } } }");
            Copy(c, "Codex (config.toml)", "[mcp_servers.nextra-axisvm-toolbox]\ncommand = '" + exe + "'\nargs = [\"mcp\"]");
            Card o = Step("With nextra.axisvm and nextra.rhinogh", "Gives those assistants the toolbox scripts and its skill. Your own files there stay as they are."); KitButton add = new KitButton("Add the toolbox to them", Look.Quiet) { Enabled = there };
            add.Click += (s, e) => { try { Outcome = Setup.Run(System.IO.Path.GetDirectoryName(exe), Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"NextraToolbox\backups"), false, false, true); } catch (Exception ex) { Outcome = ex.Message; } };
            o.Put(add);
            Card t = Step("What it can do", Registry.All.Count + " tools. It works only on a model that is open, and Ctrl+Z takes back what it changes.");
            t.Put(new Words(string.Join("\n", Registry.All.GroupBy(x => x.Group).Select(g => g.Key.Substring(3) + ": " + string.Join(", ", g.Select(x => x.Name.Replace('_', ' '))))), Kit.Body, Kit.Ink2));
            Ok.Text = "Close"; Ok.DialogResult = DialogResult.OK; Cancel.Visible = false;
        }
        private static void Copy(Card c, string name, string text)
        {
            KitButton b = new KitButton("Copy for " + name, Look.Quiet); b.Click += (s, e) => { try { Clipboard.SetText(text); b.Text = "Copied"; } catch { } };
            c.Put(b);
        }
    }
}
