using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

namespace Ff8.Launcher.Accessibility;

internal sealed class SettingsAccessibilitySession
{
    private readonly Form form;
    private readonly List<Control> controls = new();
    private readonly FieldInfo stockControlIndex;
    private readonly Timer announceTimer = new() { Interval = 75 };
    private LauncherSpeech speech;
    private bool shown;
    private string lastDescription;

    internal SettingsAccessibilitySession(Form form)
    {
        this.form = form;
        stockControlIndex = form.GetType().GetField("controlIndex", BindingFlags.Instance | BindingFlags.Public)
            ?? throw new MissingFieldException(form.GetType().FullName, "controlIndex");
    }

    internal void Attach()
    {
        AddSetting<ComboBox>("languageBox", "textLbl");
        AddSetting<TrackBar>("volTrackBar", "masterVolumeLbl");
        AddSetting<ComboBox>("resolutionBox", "resolutionLbl");
        AddSetting<ComboBox>("screenModeBox", "screenModeLbl");
        AddSetting<ComboBox>("DisplayComboBox", "DisplayLbl");
        AddButton("okBtn");
        AddButton("cancelBtn");
        AddButton("applyBtn");
        announceTimer.Tick += OnAnnouncementTick;
        form.Shown += OnShown;
        form.Disposed += (_, _) => announceTimer.Dispose();
    }

    private void AddSetting<T>(string name, string labelName) where T : Control
    {
        T control = Find<T>(name);
        Label label = Find<Label>(labelName);
        SettingsAccessibility.NameControl(control, label);
        label.TextChanged += (_, _) => SettingsAccessibility.NameControl(control, label);
        Add(control);
        if (control is ComboBox combo)
        {
            combo.SelectedIndexChanged += OnValueChanged;
        }
        else if (control is TrackBar slider)
        {
            slider.ValueChanged += OnValueChanged;
        }
    }

    private void AddButton(string name)
    {
        Button button = Find<Button>(name);
        SettingsAccessibility.NameButton(button);
        button.TextChanged += (_, _) => SettingsAccessibility.NameButton(button);
        Add(button);
    }

    private T Find<T>(string name) where T : Control => form.Controls.Find(name, true).OfType<T>().Single();

    private void Add(Control control)
    {
        control.TabIndex = controls.Count;
        control.TabStop = true;
        controls.Add(control);
        control.Enter += OnFocusChanged;
    }

    private void OnShown(object sender, EventArgs args)
    {
        speech = Bootstrap.GetOwnerSpeech(form.Owner);
        if (form.ActiveControl == null || !controls.Contains(form.ActiveControl))
        {
            form.ActiveControl = controls[0];
        }

        shown = true;
        if (speech != null)
        {
            speech.ResetDeduplication();
            AnnounceControl(true);
        }
    }

    private void OnFocusChanged(object sender, EventArgs args)
    {
        var control = (Control)sender;
        stockControlIndex.SetValue(form, controls.IndexOf(control));
        if (shown)
        {
            QueueAnnouncement();
        }
    }

    private void OnValueChanged(object sender, EventArgs args)
    {
        var control = (Control)sender;
        if (shown && form.Visible && (control.ContainsFocus || form.ActiveControl == control))
        {
            QueueAnnouncement();
        }
    }

    private void QueueAnnouncement()
    {
        announceTimer.Stop();
        announceTimer.Start();
    }

    private void OnAnnouncementTick(object sender, EventArgs args)
    {
        announceTimer.Stop();
        if (form.Visible && Form.ActiveForm == form && controls.Contains(form.ActiveControl))
        {
            AnnounceControl(false);
        }
    }


    private void AnnounceControl(bool includeTitle)
    {
        string description = SettingsAccessibility.Describe(form.ActiveControl);
        if (speech == null || string.IsNullOrWhiteSpace(description) || description == lastDescription)
        {
            return;
        }

        if (speech.Speak(includeTitle ? form.Text + ". " + description : description))
        {
            lastDescription = description;
        }
    }

}