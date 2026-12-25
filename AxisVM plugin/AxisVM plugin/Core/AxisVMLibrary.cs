using System;
using System.IO;
using System.Reflection;

namespace AxisVM_plugin.Core
{
    /// <summary>
    /// The add-ons are built once, against AxisVM X8 (Interop.AxisVM.FW4, version 18.100). When AxisVM hands over an array of
    /// records (forces, reactions, section data), .NET asks for that library by that version, and AxisVM 2027 has its own newer
    /// one: everything that reads such an array failed there. This gives .NET the library of the AxisVM that is running.
    /// </summary>
    public static class AxisVMLibrary
    {
        private const string Name = "Interop.AxisVM.FW4";
        private static bool ready;

        /// <summary>Called by the static constructor of every add-on: AxisVM starts some with Plugin_Init and some with Addon_Init. Does nothing where the versions agree.</summary>
        public static void UseTheRunningOne()
        {
            if (ready) return;
            ready = true;
            AppDomain.CurrentDomain.AssemblyResolve += Resolve;
        }

        private static Assembly Resolve(object sender, ResolveEventArgs e)
        {
            try
            {
                if (!string.Equals(new AssemblyName(e.Name).Name, Name, StringComparison.OrdinalIgnoreCase)) return null;
                string file = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, Name + ".dll");
                if (File.Exists(file)) return Assembly.LoadFrom(file);   // the one of the AxisVM that is running
                foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies()) if (string.Equals(a.GetName().Name, Name, StringComparison.OrdinalIgnoreCase)) return a;
                return null;
            }
            catch { return null; }
        }
    }
}
