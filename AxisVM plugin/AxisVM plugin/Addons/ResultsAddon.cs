using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using AxisVM;
using AxisVMDotNetAddonPluginInterface_v1_0;

namespace AxisVM_plugin.Addons
{
    public class ResultsAddon : IAxisVMDotNetAddonPluginInterface_v1_0
    {
        static ResultsAddon() { AxisVM_plugin.Core.AxisVMLibrary.UseTheRunningOne(); }

        public int Version { get { return 1; } }
        public int SubVersion { get { return 0; } }

        public int AxisVMMainFormHandle { get; set; }
        public int AxisVMApplicationHandle { get; set; }

        public string Plugin_MenuItemText { get { return "N. Results   (WIP)"; } }

        public string Plugin_GetTranslatedMenuItemText(int PrgLang)
        {
            return "N. Results   (WIP)";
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

            return AxisVM_plugin.Functions.ResultsFunction.Execute((IAxisVMApplication)iAxisVMApp, AxisVMMainFormHandle);
        }

        // Addon methods (toolbar)
        public string Addon_HintText { get { return "Results: every result on the model and in a table, linear and nonlinear, and to Rhino"; } }
        public string Addon_GetTranslatedHintText(int PrgLang) { return "N. Results   (WIP)"; }
        public int Addon_IsItemEnabled(object iAxisVMApp) { return 1; }
        public int Addon_IsItemVisible(object iAxisVMApp) { return 1; }
        public int Addon_IsModalWindow { get { return 0; } }
        
        public byte[] Addon_IconBitmap { get { return AxisVM_plugin.Core.AddonIcons.Results(24); } }

        
        public int Addon_IconBitmapTransparentColor { get { return ColorTranslator.ToWin32(Color.Magenta); } }
        public int Addon_ButtonPlaceFormId { get { return 0; } }
        public int Addon_ButtonPlaceToolbarId { get { return 4; } } // Static (results) toolbar
        public int Addon_FormHandle { get; set; }

        public void Addon_Init(object iAxisVMApp) { }
        public void Addon_Deinit(object iAxisVMApp) { }

        public int Addon_Execute(object iAxisVMApp)
        {
            return Plugin_Execute(iAxisVMApp);
        }
    }
}


