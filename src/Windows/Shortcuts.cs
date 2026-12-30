using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;

namespace DexOrgan
{
    internal static class Shortcuts
    {
        /// <summary>File name a .lnk points to, or "" if it cannot be read. Read only.</summary>
        public static string TargetName(string lnkPath)
        {
            object shell = null;
            object link = null;
            try
            {
                Type type = Type.GetTypeFromProgID("WScript.Shell");
                if (type == null) return "";
                shell = Activator.CreateInstance(type);
                link = type.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath });
                object target = link.GetType().InvokeMember("TargetPath", BindingFlags.GetProperty, null, link, null);
                string text = target as string;
                return string.IsNullOrEmpty(text) ? "" : Path.GetFileName(text);
            }
            catch (Exception)
            {
                return "";
            }
            finally
            {
                if (link != null && Marshal.IsComObject(link)) Marshal.ReleaseComObject(link);
                if (shell != null && Marshal.IsComObject(shell)) Marshal.ReleaseComObject(shell);
            }
        }
    }
}
