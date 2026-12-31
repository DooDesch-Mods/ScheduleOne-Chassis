using System;
using System.Collections.Generic;
using System.Text;
using Chassis.Api;
using Chassis.Net;
using Chassis.Seating;
using UnityEngine.InputSystem;
#if IL2CPP
using Il2CppInterop.Runtime;
using Il2CppScheduleOne.UI.Input;
using DescriptorList = Il2CppSystem.Collections.Generic.List<Il2CppScheduleOne.UI.Input.InputPromptsDescriptorData>;
using ActionRefList = Il2CppSystem.Collections.Generic.List<UnityEngine.InputSystem.InputActionReference>;
#else
using ScheduleOne.UI.Input;
using DescriptorList = System.Collections.Generic.List<ScheduleOne.UI.Input.InputPromptsDescriptorData>;
using ActionRefList = System.Collections.Generic.List<UnityEngine.InputSystem.InputActionReference>;
#endif

namespace Chassis.Vehicles
{
    /// <summary>
    /// Adds the keys of the current vehicle to the key hints at the bottom left, next to the game's own Headlights /
    /// Handbrake / Exit Vehicle. The list follows the vehicle and the seat: First Person in a seat with a Chassis
    /// profile, Horn and (with indicator lamps in the profile) Indicators for the driver, Push and Let Go while pushing
    /// (<see cref="ChassisApi.PoseAsPusher"/>), then whatever mods add through <see cref="ChassisApi.AddKeyHint(string, string, Func{KeyHintContext, bool}, KeyCode[])"/>.
    ///
    /// The hint strip only draws descriptors that point at an input action. The Chassis keys are plain keys, so each
    /// gets an action of its own bound to the key; the strip reads only its binding path to pick the key picture.
    /// Push and Let Go use the game's own actions, so they follow the player's bindings.
    /// </summary>
    internal static class KeyHints
    {
        private const string ModuleId = "chassis_vehicle_keys";

        private sealed class Entry
        {
            internal string Id, Label;
            /// <summary>Assembly of the mod that added the hint; its tables translate the label. Null for Chassis' own hints.</summary>
            internal System.Reflection.Assembly Owner;
            internal string Text => L10n.TFor(Owner, Label);
            internal Func<KeyHintContext, bool> Show;
            internal Func<KeyCode[]> Keys;
            /// <summary>Names of the game's own input actions (Controls asset), for keys the player can rebind.</summary>
            internal string[] Buttons;
            /// <summary>Listed after the mod entries, so a mod's own keys sit next to the ones the driver uses most.</summary>
            internal bool Last;
        }

        private static readonly List<Entry> _builtIn = new List<Entry>
        {
            new Entry { Id = "chassis.firstperson", Label = L10n.N("First Person"), Keys = () => new[] { FirstPersonView.Key },
                Show = c => !c.Pushing && Occupants.Of(Player.Local) != null },
            new Entry { Id = "chassis.horn", Label = L10n.N("Horn"), Keys = () => new[] { Horn.Key }, Show = c => c.Driver },
            new Entry { Id = "chassis.ignition", Label = L10n.N("Ignition"), Keys = () => new[] { Bindings.Ignition.Key },
                Show = c => !c.Pushing && c.Vehicle != null && Occupants.Of(Player.Local) != null && Ignition.Has(c.Vehicle) },
            new Entry { Id = "chassis.gears", Label = L10n.N("Gear Up / Down"), Keys = () => new[] { Bindings.GearUp.Key, Bindings.GearDown.Key },
                Show = c => c.Driver && ChassisApi.IsManual(c.Vehicle) },
            new Entry { Id = "chassis.gearmode", Label = L10n.N("Manual / Automatic"), Keys = () => new[] { Bindings.GearMode.Key },
                Show = c => c.Driver && Transmission.Switchable(Transmission.Of(c.Vehicle)) },
            new Entry { Id = "chassis.indicators", Label = L10n.N("Indicators"), Keys = () => new[] { Indicators.LeftKey, Indicators.RightKey },
                Show = c => c.Driver && Indicators.CanSignal(c.Vehicle, c.Profile), Last = true },
            new Entry { Id = "chassis.push", Label = L10n.N("Push"), Show = c => c.Pushing, Buttons = new[] { "Motion" } },
            new Entry { Id = "chassis.letgo", Label = L10n.N("Let Go"), Show = c => c.Pushing, Buttons = new[] { "Interact" } },
        };

        private static readonly List<Entry> _mods = new List<Entry>();
        private static readonly HashSet<string> _failed = new HashSet<string>();
        private static readonly KeyHintContext _context = new KeyHintContext();
        private static readonly List<Entry> _shown = new List<Entry>();
        private static readonly List<KeyCode[]> _shownKeys = new List<KeyCode[]>();
        private static readonly StringBuilder _sig = new StringBuilder();
        private static readonly Dictionary<string, InputPromptsData> _cache = new Dictionary<string, InputPromptsData>();
        /// <summary>Per signature and drawn line: the key picture labels to write over the game's, null to keep its own.</summary>
        private static readonly Dictionary<string, List<string[]>> _labels = new Dictionary<string, List<string[]>>();

        /// <summary>
        /// Drawn in place of a key the strip has no picture for: the space bar's wide key, labelled with the real key's name.
        /// The strip drops a key without a picture silently (Left Ctrl has none).
        /// </summary>
        private const string FallbackPath = "<Keyboard>/space";

        private static string _shownSig;
        private static bool _loaded;   // the strip took the module, so a missing module later was removed by the game

        internal static void Add(string id, string label, Func<KeyHintContext, bool> show, Func<KeyCode[]> keys, System.Reflection.Assembly owner = null)
        {
            if (string.IsNullOrEmpty(id)) throw new ArgumentException("a key hint needs an id");
            if (string.IsNullOrEmpty(label)) throw new ArgumentException("a key hint needs a label");
            _mods.RemoveAll(e => e.Id == id);
            _mods.Add(new Entry { Id = id, Label = label, Show = show, Keys = keys, Owner = owner });
            _failed.Remove(id);
            Core.Log.Msg("[KeyHints] a mod added '" + label + "' (" + id + ").");
        }

        internal static bool Remove(string id)
        {
            bool removed = _mods.RemoveAll(e => e.Id == id) > 0;
            if (removed) Core.Log.Msg("[KeyHints] a mod removed " + id + ".");
            return removed;
        }

        /// <summary>Builds the panel again, for label changes from the console.</summary>
        internal static void Rebuild()
        {
            _cache.Clear();
            _labels.Clear();
            _shownSig = null;
        }

        internal static void Reset()
        {
            _shownSig = null;
            _loaded = false;
        }

        internal static void Tick()
        {
            string want = Collect() ? Signature() : null;
            var prompts = Singleton<InputPromptsManager>.InstanceExists ? Singleton<InputPromptsManager>.Instance : null;
            // A game state that was active when the panel loaded keeps it in its list and loads it again by id when it
            // becomes active once more (the vehicle state on the next entry, the player state after a menu). Outside a
            // vehicle that would show stale keys, so the panel goes.
            if (want == null && _shownSig == null && prompts != null && Time.frameCount % 30 == 0 && prompts.HasActivePrompt(ModuleId))
            {
                Core.Log.Msg("[KeyHints] a game state showed the vehicle key hints again outside a vehicle - removed.");
                prompts.UnloadModule(ModuleId);
            }
            // Vanilla screens (character creator, menus) can clear the hint modules behind our back; put it back.
            if (want != null && want == _shownSig && prompts != null && _loaded && Time.frameCount % 30 == 0 && !prompts.HasActivePrompt(ModuleId))
            {
                Core.Log.Msg("[KeyHints] the game removed the vehicle key hints - showing them again.");
                _shownSig = null;
            }
            // A change of input device redraws every panel with the game's labels again.
            else if (want != null && want == _shownSig && _loaded && Time.frameCount % 30 == 0) ShortLabels(prompts, want, false);
            if (want == _shownSig) return;
            _shownSig = want;
            _loaded = false;

            if (prompts == null) { Core.Log.Warning("[KeyHints] no InputPromptsManager - the vehicle keys are not shown."); return; }
            if (prompts.HasActivePrompt(ModuleId)) prompts.UnloadModule(ModuleId);
            if (want == null) return;
            if (want.Length == 0) { Core.Log.Msg("[KeyHints] this seat offers no Chassis keys."); return; }

            var data = Data(want, prompts);
            if (data == null) return;
            Register(prompts, data);
            prompts.LoadModule(data, EInputPromptPosition.BottomLeftInGame, null);
            _loaded = prompts.HasActivePrompt(ModuleId);
            if (_loaded) { Core.Log.Msg("[KeyHints] shown in the key hints: " + want + "."); CheckDrawn(prompts, data.Descriptors.Count); ShortLabels(prompts, want, true); }
            else Core.Log.Warning("[KeyHints] the key hints refused the vehicle keys (" + want + ").");
        }

        /// <summary>Fills the context and the entries to show; false when the local player is in no vehicle.</summary>
        private static bool Collect()
        {
            _shown.Clear();
            _shownKeys.Clear();
            var lp = Player.Local;
            if (lp == null) return false;
            LandVehicle lv = null;
            // A seat wins over pushing: the hints follow the vehicle the player sits in.
            var pushed = lp.CurrentVehicle == null ? ChassisApi.PushedBy(lp) : null;
            bool pushing = pushed != null;
            if (pushing) lv = pushed;
            else if (lp.CurrentVehicle != null) lv = lp.CurrentVehicle.GetComponent<LandVehicle>();
            if (lv == null) return false;

            _context.Vehicle = lv;
            _context.Profile = ChassisApi.For(lv);
            _context.Pushing = pushing;
            _context.Driver = !pushing && lv.LocalPlayerIsDriver;
            _context.Seat = pushing ? -1 : SeatOf(lv, lp);

            foreach (var e in _builtIn) if (!e.Last) Consider(e);
            foreach (var e in _mods) Consider(e);
            foreach (var e in _builtIn) if (e.Last) Consider(e);
            return true;
        }

        private static void Consider(Entry e)
        {
            if (_failed.Contains(e.Id)) return;
            try
            {
                if (e.Show != null && !e.Show(_context)) return;
                KeyCode[] keys = e.Keys != null ? e.Keys() : null;
                if (e.Buttons == null && (keys == null || keys.Length == 0)) return;
                _shown.Add(e);
                _shownKeys.Add(keys);
            }
            catch (Exception ex)
            {
                _failed.Add(e.Id);
                Core.Log.Error("[KeyHints] the key hint '" + e.Label + "' (" + e.Id + ") failed and is hidden until it is added again: " + ex);
            }
        }

        private static int SeatOf(LandVehicle lv, Player p)
        {
            var seats = lv.Seats;
            if (seats == null) return -1;
            for (int i = 0; i < seats.Length; i++) if (seats[i] != null && seats[i].Occupant == p) return i;
            return -1;
        }

        private static string Signature()
        {
            _sig.Clear();
            for (int i = 0; i < _shown.Count; i++)
            {
                if (i > 0) _sig.Append(", ");
                var e = _shown[i];
                if (e.Buttons != null) foreach (var b in e.Buttons) _sig.Append(b).Append(' ');
                else foreach (var k in _shownKeys[i]) _sig.Append(k).Append(' ');
                _sig.Append(e.Text);
            }
            return _sig.ToString();
        }

        private static InputPromptsData Data(string sig, InputPromptsManager prompts)
        {
            if (_cache.TryGetValue(sig, out var cached) && cached != null) return cached;

            // InputActionReference.Create only takes an action that belongs to an asset.
            var asset = Create<InputActionAsset>();
            InputActionMap map = InputActionSetupExtensions.AddActionMap(asset, "Chassis");

            var data = Create<InputPromptsData>();
            data.Id = ModuleId;
            data.Position = EInputPromptPosition.BottomLeftInGame;
            data.Descriptors = new DescriptorList();
            var labels = new List<string[]>();
            for (int i = 0; i < _shown.Count; i++)
            {
                var e = _shown[i];
                var actions = new ActionRefList();
                string[] stand = null;
                if (e.Buttons != null) GameActions(e, actions);
                else stand = KeyActions(e, _shownKeys[i], map, i, actions, prompts);
                if (actions.Count == 0) { Core.Log.Warning("[KeyHints] '" + e.Label + "' has no key the hints can draw - not shown."); continue; }
                var descriptor = Create<InputPromptsDescriptorData>();
                PromptName.Set(descriptor, e.Text);
                descriptor.DisplayColor = Color.white;
                descriptor.Actions = actions;
                data.Descriptors.Add(descriptor);
                labels.Add(e.Buttons == null && actions.Count == _shownKeys[i].Length ? Merge(ShortNames(_shownKeys[i]), stand) : null);
            }
            if (data.Descriptors.Count == 0) { Core.Log.Warning("[KeyHints] none of the vehicle keys can be drawn (" + sig + ")."); return null; }
            _cache[sig] = data;
            _labels[sig] = labels;
            return data;
        }

        /// <summary>
        /// Puts the panel under its id into the game's prompt lookup. Every game state that is active while the panel
        /// loads records it by id and loads it again by id when it becomes active again; without an entry the game logs
        /// "No input data found" on each vehicle entry. The entry always points at the panel last loaded.
        /// </summary>
        private static void Register(InputPromptsManager prompts, InputPromptsData data)
        {
            try
            {
                var lookup = prompts._inputDataLookup;
                if (lookup == null) { Core.Log.Warning("[KeyHints] the game's prompt lookup is not set - a game state reloading the vehicle keys logs an error."); return; }
                lookup[ModuleId] = data;
            }
            catch (Exception ex)
            {
                Core.Log.Warning("[KeyHints] could not put the vehicle keys into the game's prompt lookup, a game state reloading them logs an error: " + ex.Message);
            }
        }

        /// <summary>Adds an action per key; returns the labels for keys drawn on the stand-in picture, null when there are none.</summary>
        private static string[] KeyActions(Entry e, KeyCode[] keys, InputActionMap map, int index, ActionRefList into, InputPromptsManager prompts)
        {
            string[] stand = null;
            for (int k = 0; k < keys.Length; k++)
            {
                string path = ControlPath(keys[k]);
                if (path == null) { Core.Log.Warning("[KeyHints] no keyboard path for " + keys[k] + " - left out of '" + e.Label + "'."); continue; }
                InputAction action = InputActionSetupExtensions.AddAction(map, "k" + index + "_" + k, InputActionType.Button, path, null, null, null, null);
                if (!HasPicture(prompts, path))
                {
                    // The name the game would print on the key ("Strg" on a German keyboard), from the real binding.
                    string name = InputActionRebindingExtensions.GetBindingDisplayString(action, 0, InputBinding.DisplayStringOptions.DontIncludeInteractions);
                    if (string.IsNullOrEmpty(name)) name = keys[k].ToString();
                    action = InputActionSetupExtensions.AddAction(map, "k" + index + "_" + k + "_pic", InputActionType.Button, FallbackPath, null, null, null, null);
                    if (stand == null) stand = new string[keys.Length];
                    stand[k] = name;
                    Core.Log.Msg("[KeyHints] the hint strip has no picture for " + path + " - '" + e.Label + "' shows it as a wide key labelled '" + name + "'.");
                }
                into.Add(InputActionReference.Create(action));
            }
            return stand;
        }

        /// <summary>Whether the strip has a key picture for a control path; true when the list cannot be read, so the game decides.</summary>
        private static bool HasPicture(InputPromptsManager prompts, string path)
        {
            try
            {
                var list = prompts._bindingDataList;
                if (list == null) { Core.Log.Warning("[KeyHints] the hint strip's picture list is not set - " + path + " is drawn as it is."); return true; }
                for (int i = 0; i < list.Count; i++)
                    if (list[i] != null && list[i].ControlPath == path) return true;
                return false;
            }
            catch (Exception ex)
            {
                Core.Log.Warning("[KeyHints] could not read the hint strip's picture list, " + path + " is drawn as it is: " + ex.Message);
                return true;
            }
        }

        private static string[] Merge(string[] first, string[] second)
        {
            if (first == null) return second;
            if (second == null) return first;
            var r = new string[first.Length];
            for (int i = 0; i < r.Length; i++) r[i] = first[i] ?? (i < second.Length ? second[i] : null);
            return r;
        }

        /// <summary>Warns when the strip drew fewer lines than it was given; it drops a line without a usable key silently.</summary>
        private static void CheckDrawn(InputPromptsManager prompts, int given)
        {
            try
            {
                var ui = prompts._inputPromptsUI;
                if (ui == null || !ui._activePrompts.ContainsKey(ModuleId)) { Core.Log.Warning("[KeyHints] no panel " + ModuleId + " in the hint strip - cannot count the drawn keys."); return; }
                int drawn = ui._activePrompts[ModuleId]._activePrompts.Count;
                if (drawn < given) Core.Log.Warning("[KeyHints] the hint strip drew " + drawn + " of " + given + " vehicle key line(s); the rest have no key picture.");
            }
            catch (Exception ex) { Core.Log.Warning("[KeyHints] could not count the drawn key lines: " + ex.Message); }
        }

        private static void GameActions(Entry e, ActionRefList into)
        {
            if (!Singleton<GameInput>.InstanceExists) { Core.Log.Warning("[KeyHints] no GameInput - '" + e.Label + "' is not shown."); return; }
            var input = Singleton<GameInput>.Instance;
            foreach (var b in e.Buttons)
            {
                if (!input.TryGetAction(b, out InputAction action) || action == null) { Core.Log.Warning("[KeyHints] the game has no input action " + b + " - left out of '" + e.Label + "'."); continue; }
                into.Add(InputActionReference.Create(action));
            }
        }

        /// <summary>
        /// Short key picture labels for keys whose name the game takes from the operating system: the strip writes
        /// "Nach-Links" (German Windows) or "Left Arrow" into a one-letter key picture. Null where the game's label fits.
        /// </summary>
        /// <summary>Label of an arrow key picture; {0} is the arrow glyph.</summary>
        internal static string ArrowFormat = "<b><size=250%>{0}</size></b>";

        private static string[] ShortNames(KeyCode[] keys)
        {
            string[] r = null;
            for (int k = 0; k < keys.Length; k++)
            {
                string s = keys[k] == KeyCode.LeftArrow ? "←" : keys[k] == KeyCode.RightArrow ? "→" : keys[k] == KeyCode.UpArrow ? "↑" : keys[k] == KeyCode.DownArrow ? "↓" : null;
                if (s == null) continue;
                // The arrow glyphs sit small in the game font; scaled up they match the letters of the other keys.
                s = string.Format(ArrowFormat, s);
                if (r == null) r = new string[keys.Length];
                r[k] = s;
            }
            return r;
        }

        /// <summary>Writes the short and stand-in labels over the key pictures of the shown panel; the game's fields are private.</summary>
        private static void ShortLabels(InputPromptsManager prompts, string sig, bool log)
        {
            if (!_labels.TryGetValue(sig, out var labels)) return;
            bool any = false;
            foreach (var l in labels) if (l != null) { any = true; break; }
            if (!any) return;
            try
            {
                var ui = prompts._inputPromptsUI;
                if (ui == null || !ui._activePrompts.ContainsKey(ModuleId)) { if (log) Core.Log.Warning("[KeyHints] no panel " + ModuleId + " in the hint strip - the arrow keys keep the game's labels."); return; }
                var items = ui._activePrompts[ModuleId]._activePrompts;
                int fixedCount = 0;
                for (int i = 0; i < items.Count && i < labels.Count; i++)
                {
                    if (labels[i] == null) continue;
                    var images = items[i]._promptImages;
                    for (int k = 0; k < labels[i].Length && k < images.Count; k++)
                    {
                        if (labels[i][k] == null || images[k].Label == null || images[k].Label.text == labels[i][k]) continue;
                        images[k].Label.text = labels[i][k];
                        images[k].Label.gameObject.SetActive(true);
                        fixedCount++;
                    }
                }
                if (log || fixedCount > 0) Core.Log.Msg("[KeyHints] " + fixedCount + " key picture label(s) shortened.");
            }
            catch (Exception ex) { Core.Log.Error("[KeyHints] could not shorten the arrow key labels, the game's stay: " + ex.Message); }
        }

        internal static T Create<T>() where T : ScriptableObject
        {
#if IL2CPP
            var o = ScriptableObject.CreateInstance(Il2CppType.Of<T>()).Cast<T>();
#else
            var o = ScriptableObject.CreateInstance<T>();
#endif
            o.hideFlags = HideFlags.DontUnloadUnusedAsset;
            return o;
        }

        /// <summary>
        /// Input System path for a legacy key code. Input System paths name the physical key of a US layout, while a
        /// legacy letter key follows the keyboard layout, so a letter is looked up on the current layout: on QWERTZ
        /// the key labelled Y is "&lt;Keyboard&gt;/z".
        /// </summary>
        internal static string ControlPath(KeyCode key)
        {
            if (key >= KeyCode.A && key <= KeyCode.Z)
            {
                string letter = key.ToString().ToLowerInvariant();
                var keyboard = Keyboard.current;
                var control = keyboard != null ? keyboard.FindKeyOnCurrentKeyboardLayout(letter) : null;
                if (control != null) return "<Keyboard>/" + control.name;
                Core.Log.Warning("[KeyHints] no key on the current keyboard layout types '" + letter + "' - the hint uses the US position.");
                return "<Keyboard>/" + letter;
            }
            if (key >= KeyCode.Alpha0 && key <= KeyCode.Alpha9) return "<Keyboard>/" + (key - KeyCode.Alpha0);
            if (key >= KeyCode.F1 && key <= KeyCode.F12) return "<Keyboard>/" + key.ToString().ToLowerInvariant();
            switch (key)
            {
                case KeyCode.LeftArrow: return "<Keyboard>/leftArrow";
                case KeyCode.RightArrow: return "<Keyboard>/rightArrow";
                case KeyCode.UpArrow: return "<Keyboard>/upArrow";
                case KeyCode.DownArrow: return "<Keyboard>/downArrow";
                case KeyCode.Space: return "<Keyboard>/space";
                case KeyCode.Tab: return "<Keyboard>/tab";
                case KeyCode.Return: return "<Keyboard>/enter";
                case KeyCode.Backspace: return "<Keyboard>/backspace";
                case KeyCode.CapsLock: return "<Keyboard>/capsLock";
                case KeyCode.LeftShift: return "<Keyboard>/leftShift";
                case KeyCode.RightShift: return "<Keyboard>/rightShift";
                case KeyCode.LeftControl: return "<Keyboard>/leftCtrl";
                case KeyCode.RightControl: return "<Keyboard>/rightCtrl";
                case KeyCode.LeftAlt: return "<Keyboard>/leftAlt";
                case KeyCode.RightAlt: return "<Keyboard>/rightAlt";
                case KeyCode.Mouse0: return "<Mouse>/leftButton";
                case KeyCode.Mouse1: return "<Mouse>/rightButton";
                case KeyCode.Mouse2: return "<Mouse>/middleButton";
                default: return null;
            }
        }

        internal static string Describe() => "key hints: " + (_shownSig == null ? "not in a vehicle" : _shownSig.Length == 0 ? "none" : _shownSig) + (_loaded ? "" : " (not shown)") + ", " + _mods.Count + " from mods";
    }
}
