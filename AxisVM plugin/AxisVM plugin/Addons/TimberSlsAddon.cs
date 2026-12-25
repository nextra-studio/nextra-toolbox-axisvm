using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using AxisVM;
using AxisVMDotNetAddonPluginInterface_v1_0;

namespace AxisVM_plugin.Addons
{
    public class TimberSlsAddon : IAxisVMDotNetAddonPluginInterface_v1_0
    {
        static TimberSlsAddon() { AxisVM_plugin.Core.AxisVMLibrary.UseTheRunningOne(); }

        public int Version { get { return 1; } }
        public int SubVersion { get { return 0; } }

        public int AxisVMMainFormHandle { get; set; }
        public int AxisVMApplicationHandle { get; set; }

        public string Plugin_MenuItemText { get { return "N. Timber SLS Check   (WIP)"; } }

        public string Plugin_GetTranslatedMenuItemText(int PrgLang)
        {
            return "N. Timber SLS Check   (WIP)";
        }

        public int Plugin_IsMenuItemEnabled(object iAxisVMApp) { return 1; }
        public int Plugin_IsMenuItemVisible(object iAxisVMApp) { return 1; }
        public int Plugin_IsModalWindow { get { return 0; } }

        public void Plugin_Init(object iAxisVMApp) { }
        public void Plugin_Deinit(object iAxisVMApp) { }

        public int Plugin_Execute(object iAxisVMApp)
        {
            if (iAxisVMApp == null)
            {
                MessageBox.Show("AxisVM application object is null.", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return -1;
            }

            return AxisVM_plugin.Functions.TimberSlsFunction.Execute((IAxisVMApplication)iAxisVMApp, AxisVMMainFormHandle);
        }

        // Addon methods (toolbar)
        public string Addon_HintText { get { return "Timber SLS: deflection (EC5 + NL NA) and floor vibration (EC5:2004 / 2025)"; } }
        public string Addon_GetTranslatedHintText(int PrgLang) { return "N. Timber SLS Check   (WIP)"; }
        public int Addon_IsItemEnabled(object iAxisVMApp) { return 1; }
        public int Addon_IsItemVisible(object iAxisVMApp) { return 1; }
        public int Addon_IsModalWindow { get { return 0; } }
        
        public byte[] Addon_IconBitmap { get { return AxisVM_plugin.Core.AddonIcons.TimberSls(24); } }

        
        public int Addon_IconBitmapTransparentColor { get { return ColorTranslator.ToWin32(Color.Magenta); } }
        public int Addon_ButtonPlaceFormId { get { return 0; } }
        public int Addon_ButtonPlaceToolbarId { get { return 10; } } // Timber design toolbar
        public int Addon_FormHandle { get; set; }

        public void Addon_Init(object iAxisVMApp) { }
        public void Addon_Deinit(object iAxisVMApp) { }

        public int Addon_Execute(object iAxisVMApp)
        {
            return Plugin_Execute(iAxisVMApp);
        }
    }
}


