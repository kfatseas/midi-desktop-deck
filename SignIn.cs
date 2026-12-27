using System;
using System.IO;
using System.Reflection;
using Microsoft.Win32;

namespace AkaiControl
{
    // One opt-in registration for the Windows user, independent of Deck profiles.
    internal static class SignIn
    {
        internal const string TrayArgument = "--tray";
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string ValueName = "APC Deck";

        internal static string Command(string executable)
        {
            string command = "\"" + Path.GetFullPath(executable) + "\" " + TrayArgument;
            if (command.Length > 260)
                throw new InvalidOperationException("Move Deck.exe to a shorter path to start it with Windows.");
            return command;
        }

        static string CurrentCommand
        {
            get { return Command(Assembly.GetExecutingAssembly().Location); }
        }

        internal static bool Enabled
        {
            get
            {
                using (var key = Registry.CurrentUser.OpenSubKey(RunKey))
                    return key != null && String.Equals(key.GetValue(ValueName) as string,
                        CurrentCommand, StringComparison.OrdinalIgnoreCase);
            }
            set
            {
                if (value)
                {
                    using (var key = Registry.CurrentUser.CreateSubKey(RunKey))
                        key.SetValue(ValueName, CurrentCommand, RegistryValueKind.String);
                }
                else
                {
                    using (var key = Registry.CurrentUser.OpenSubKey(RunKey,true))
                        if (key != null && String.Equals(key.GetValue(ValueName) as string,
                            CurrentCommand, StringComparison.OrdinalIgnoreCase))
                            key.DeleteValue(ValueName,false);
                }
            }
        }
    }
}
