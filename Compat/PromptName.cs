using System;
using DooDesch.Compat;
using MelonLoader;
#if IL2CPP
using Il2CppScheduleOne.UI.Input;
#else
using ScheduleOne.UI.Input;
#endif

namespace Chassis.Vehicles
{
    /// <summary>
    /// Sets the label of a hint-strip line. Game 0.4.7 has a writable <c>DisplayName</c>; since 0.4.8 it is read-only
    /// and returns the value of the <c>LocalizableString _displayName</c>, so the text goes in as a non-localized value.
    /// </summary>
    internal static class PromptName
    {
        private const string LocalizableTypeIl2Cpp = "Il2CppScheduleOne.Core.Localization.LocalizableString";
        private const string LocalizableType = "ScheduleOne.Core.Localization.LocalizableString";

        internal static void Set(InputPromptsDescriptorData descriptor, string text)
        {
            if (!GameCompat.TryGet<object>(descriptor, out var localizable, "_displayName"))
            {
                // Game 0.4.7: plain writable string.
                if (!GameCompat.Set(descriptor, text, "DisplayName"))
                    MelonLogger.Warning("[KeyHints] could not set the label '" + text + "' on the hint line.");
                return;
            }

            try
            {
                bool created = false;
                if (localizable == null)
                {
                    var type = GameCompat.FindType(LocalizableTypeIl2Cpp) ?? GameCompat.FindType(LocalizableType);
                    if (type == null) { MelonLogger.Warning("[KeyHints] the game has no LocalizableString type - the label '" + text + "' is not set."); return; }
                    localizable = Activator.CreateInstance(type);
                    created = true;
                }

                GameCompat.Call(localizable, new[] { "SetNonLocalizedString" }, text);
                var setMode = GameCompat.FindMethod(localizable.GetType(), new[] { "SetMode" }, 1);
                if (setMode != null) setMode.Invoke(localizable, new[] { Enum.ToObject(setMode.GetParameters()[0].ParameterType, 0) });
                else MelonLogger.Warning("[KeyHints] LocalizableString has no SetMode - the label '" + text + "' may follow the game language.");
                if (created) GameCompat.Set(descriptor, localizable, "_displayName");
            }
            catch (Exception e)
            {
                MelonLogger.Error("[KeyHints] could not set the label '" + text + "' on the hint line: " + e);
            }
        }
    }
}
