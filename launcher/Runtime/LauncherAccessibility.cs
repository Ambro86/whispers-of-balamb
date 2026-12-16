using System;
using System.Collections;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using System.Windows.Automation.Provider;
using System.Windows.Forms;

namespace Ff8.Launcher.Accessibility;

internal sealed class LauncherAccessibility : IMessageFilter
{
    internal const int ButtonCount = 3;

    private static readonly string[] EnglishNames = { "Play", "Options", "Exit" };
    private static readonly string[] FrenchNames = { "Jouer", "Paramètres", "Sortir" };
    private static readonly string[] ItalianNames = { "Gioca", "Opzioni", "Esci" };
    private static readonly string[] GermanNames = { "Spiel", "Einstellungen", "Beenden" };
    private static readonly string[] SpanishNames = { "Jugar", "Configuración", "Salir" };
    private static readonly string[] JapaneseNames = { "Play", "Setting", "Exit" };

    private readonly Lazy<LauncherUiaProvider> uia;
    private Button keyboardTarget;
    private PrismNativeSpeaker speaker;
    private IList visualButtons;
    private Func<Rectangle>[] buttonBounds;
    private FieldInfo controlIndexField;
    private FieldInfo canPressPlayField;
    private Action<int> focusChoice;
    private Action commitChoice;
    private Action<object, KeyEventArgs> stockKeyDown;
    private Action<object, KeyEventArgs> stockKeyUp;
    private volatile int selectedIndex;
    private volatile string language = "en";
    private bool ready;

    internal LauncherAccessibility(Form form)
    {
        Form = form;
        uia = new Lazy<LauncherUiaProvider>(() => new LauncherUiaProvider(this));
    }

    internal Form Form { get; }
    internal LauncherUiaProvider UiaProvider => uia.Value;
    internal LauncherSpeech Speech { get; private set; }
    internal int AccessibleButtonIndex => selectedIndex;
    internal bool HasKeyboardFocus => IsForeground();

    internal void Attach()
    {
        if (keyboardTarget != null)
        {
            return;
        }

        const BindingFlags instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        Type type = Form.GetType();
        visualButtons = (IList)type.GetField("ButtonList", instance).GetValue(Form);
        if (visualButtons.Count != ButtonCount)
        {
            throw new InvalidOperationException("The launcher button list did not match this build.");
        }

        buttonBounds = new Func<Rectangle>[ButtonCount];
        for (int index = 0; index < ButtonCount; index++)
        {
            object button = visualButtons[index];
            MethodInfo getter = button.GetType().GetProperty("Bound", instance).GetGetMethod();
            buttonBounds[index] = (Func<Rectangle>)Delegate.CreateDelegate(typeof(Func<Rectangle>), button, getter);
        }

        controlIndexField = type.GetField("controlIndex", instance);
        canPressPlayField = type.GetField("CanPressPlay", instance);
        focusChoice = (Action<int>)Bind(typeof(Action<int>), "FocusOnlyOne");
        commitChoice = (Action)Bind(typeof(Action), "CommitButton");
        stockKeyDown = (Action<object, KeyEventArgs>)Bind(typeof(Action<object, KeyEventArgs>), "FF8Launcher_KeyDown");
        stockKeyUp = (Action<object, KeyEventArgs>)Bind(typeof(Action<object, KeyEventArgs>), "FF8Launcher_KeyUp");
        selectedIndex = Math.Max(0, Math.Min(ButtonCount - 1, (int)controlIndexField.GetValue(Form)));
        RefreshLanguage();

        speaker = PrismNativeSpeaker.TryCreate(Path.Combine(Bootstrap.SupportDirectory, "prism.dll"), Bootstrap.Log);
        Speech = new LauncherSpeech(speaker, Bootstrap.Log);
        keyboardTarget = new Button
        {
            AccessibleName = GetAccessibleButtonName(selectedIndex),
            BackColor = Color.Black,
            FlatStyle = FlatStyle.Flat,
            ForeColor = Color.Black,
            Location = Point.Empty,
            Name = "AccessibilityKeyboardFocus",
            Size = new Size(1, 1),
            TabStop = false,
            UseVisualStyleBackColor = false
        };
        keyboardTarget.FlatAppearance.BorderSize = 0;
        keyboardTarget.Click += (_, _) => InvokeAccessibleButton(selectedIndex);
        Form.Controls.Add(keyboardTarget);
        keyboardTarget.BringToFront();
        Form.Shown += OnShown;
        Form.Activated += OnActivated;
        Form.Disposed += OnDisposed;
        Application.AddMessageFilter(this);
        Bootstrap.Log("Launcher accessibility attached to the stock Play, Settings and Exit handlers.");

        Delegate Bind(Type delegateType, string method) =>
            Delegate.CreateDelegate(delegateType, Form, type.GetMethod(method, instance));
    }

    internal string GetAccessibleButtonName(int index)
    {
        string[] names = language switch
        {
            "fr" => FrenchNames,
            "it" => ItalianNames,
            "de" => GermanNames,
            "es" => SpanishNames,
            "ja" => JapaneseNames,
            _ => EnglishNames
        };
        return names[index];
    }

    internal Rectangle GetAccessibleButtonBounds(int index)
    {
        return buttonBounds == null || index < 0 || index >= ButtonCount
            ? Rectangle.Empty : Form.RectangleToScreen(buttonBounds[index]());
    }

    internal bool IsAccessibleButtonEnabled(int index)
    {
        return index >= 0 && index < ButtonCount && Form.Enabled &&
            (index != 0 || canPressPlayField == null || (bool)canPressPlayField.GetValue(Form));
    }

    internal void SelectAccessibleButton(int index)
    {
        if (focusChoice != null && CanOperate() && index >= 0 && index < ButtonCount)
        {
            focusChoice(index);
            Form.Invalidate();
        }
    }

    internal void InvokeAccessibleButton(int index)
    {
        if (commitChoice == null || !CanOperate() || !IsAccessibleButtonEnabled(index))
        {
            return;
        }

        SelectAccessibleButton(index);
        Bootstrap.Log("Invoking stock launcher choice: " + GetAccessibleButtonName(index));
        commitChoice();
    }

    internal void SelectionChanged(int index)
    {
        if (index < 0 || index >= ButtonCount)
        {
            return;
        }

        selectedIndex = index;
        RefreshLanguage();
        if (keyboardTarget != null && !keyboardTarget.IsDisposed)
        {
            keyboardTarget.AccessibleName = GetAccessibleButtonName(index);
        }
        if (ready && IsForeground())
        {
            AnnounceChoice(false);
        }
    }

    internal void ButtonHovered(object button)
    {
        if (!ready || visualButtons == null || !IsForeground())
        {
            return;
        }

        int index = visualButtons.IndexOf(button);
        if (index >= 0 && index != selectedIndex)
        {
            controlIndexField.SetValue(Form, index);
            SelectionChanged(index);
        }
    }

    internal void FocusLauncher()
    {
        if (keyboardTarget == null || keyboardTarget.IsDisposed || !CanOperate())
        {
            return;
        }

        keyboardTarget.AccessibleName = GetAccessibleButtonName(selectedIndex);
        Form.ActiveControl = keyboardTarget;
        keyboardTarget.Select();
        keyboardTarget.Focus();
    }

    public bool PreFilterMessage(ref Message message)
    {
        const int WmKeyDown = 0x0100;
        const long Repeated = 1L << 30;
        if (message.Msg != WmKeyDown || !IsForeground() ||
            (message.HWnd != Form.Handle && message.HWnd != keyboardTarget.Handle))
        {
            return false;
        }

        Keys modifiers = Control.ModifierKeys;
        if ((modifiers & (Keys.Control | Keys.Alt)) != 0)
        {
            return false;
        }

        var key = (Keys)(int)message.WParam;
        switch (key)
        {
            case Keys.Left:
            case Keys.Right:
            case Keys.A:
            case Keys.D:
            case Keys.Tab:
                if ((message.LParam.ToInt64() & Repeated) == 0)
                {
                    if (key == Keys.Tab)
                    {
                        key = (modifiers & Keys.Shift) != 0 ? Keys.Left : Keys.Right;
                    }
                    var input = new KeyEventArgs(key);
                    stockKeyDown(Form, input);
                    stockKeyUp(Form, input);
                }
                return true;

            case Keys.Return:
            case Keys.X:
            case Keys.Space:
                if ((message.LParam.ToInt64() & Repeated) == 0)
                {
                    InvokeAccessibleButton(selectedIndex);
                }
                return true;

            default:
                return false;
        }
    }

    private void OnShown(object sender, EventArgs args)
    {
        ready = true;
        RefreshLanguage();
        FocusLauncher();
        Form.BeginInvoke((MethodInvoker)(() =>
        {
            if (!IsForeground())
            {
                return;
            }

            FocusLauncher();
            AnnounceChoice(true);
        }));
    }

    private void OnActivated(object sender, EventArgs args)
    {
        if (!ready)
        {
            return;
        }

        Form.BeginInvoke((MethodInvoker)(() =>
        {
            if (!IsForeground())
            {
                return;
            }

            RefreshLanguage();
            FocusLauncher();
            AnnounceChoice(false);
        }));
    }

    private void OnDisposed(object sender, EventArgs args)
    {
        ready = false;
        Application.RemoveMessageFilter(this);
        speaker?.Dispose();
    }

    private void AnnounceChoice(bool includeTitle)
    {
        string name = GetAccessibleButtonName(selectedIndex);
        if (Speech.Speak(includeTitle ? Form.Text + ". " + name : name))
        {
            return;
        }

        if (AutomationInteropProvider.ClientsAreListening)
        {
            AutomationInteropProvider.RaiseAutomationEvent(
                AutomationElementIdentifiers.AutomationFocusChangedEvent,
                UiaProvider.GetChild(selectedIndex),
                new AutomationEventArgs(AutomationElementIdentifiers.AutomationFocusChangedEvent));
        }
    }

    private void RefreshLanguage() =>
        language = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;

    private bool CanOperate() => !Form.IsDisposed && Form.IsHandleCreated && Form.Visible && Form.Enabled;

    private bool IsForeground() => CanOperate() && GetForegroundWindow() == Form.Handle;

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();
}