// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>The language box in Settings: first, in each language's own name, with "Windows default" ahead of them.</summary>
[Collection(WindowsCollection.Name)]
public sealed class SettingsLanguageTests
{
    private static SettingsWindow Make(TraySettings? settings = null, UiLanguage? windowsGives = null)
    {
        UiLanguage gives = windowsGives ?? UiLanguage.English;
        var window = new SettingsWindow(settings ?? new TraySettings(), startWithWindows: false, (_, _) => null, windowsLanguage: () => gives)
        {
            StartPosition = FormStartPosition.Manual,
            Location = new Point(-32000, -32000),
            ShowInTaskbar = false,
            Opacity = 0,
        };
        window.Show();
        return window;
    }

    private static ComboBox LanguageBox(Control window) =>
        TextWalk.Descendants(window).OfType<ComboBox>().Single(box => box.AccessibleName is "Language" or "Idioma");

    private static string[] Items(ComboBox box) => [.. box.Items.Cast<object>().Select(item => item.ToString()!)];

    [Fact]
    public void TheLanguageSection_IsTheFirst_AndItsBoxIsTheFirstThingTabReaches()
    {
        using SettingsWindow window = Make();

        string[] texts = [.. TextWalk.Of(window).Select(text => text.Text)];
        Assert.True(Array.IndexOf(texts, "General") < Array.IndexOf(texts, "Language"), "Language is the first row of the first card");
        Assert.True(Array.IndexOf(texts, "Language") < Array.IndexOf(texts, "Key notation"), "and above the other settings");

        // GetNextControl goes round, so the walk is bounded: the first control that takes Tab, in Tab order.
        Control? next = window;
        for (int step = 0; step < 200; step++)
        {
            next = window.GetNextControl(next, forward: true);
            if (next is null || next.TabStop)
            {
                break;
            }
        }

        Assert.Same(LanguageBox(window), next);
    }

    [Fact]
    public void TheBox_ListsWindowsDefault_ThenEachLanguageInItsOwnName_AndIsNamedForNarrator()
    {
        using SettingsWindow window = Make();
        ComboBox box = LanguageBox(window);

        Assert.Equal(["Windows default (English)", "English", "Español"], Items(box));
        Assert.Equal("Language", box.AccessibleName);
        Assert.Equal(ComboBoxStyle.DropDownList, box.DropDownStyle);
    }

    [Fact]
    public void WindowsDefault_NamesWhatWindowsGives()
    {
        using SettingsWindow window = Make(windowsGives: UiLanguage.Spanish);

        Assert.Equal("Windows default (Español)", Items(LanguageBox(window))[0]);
    }

    [Fact]
    public void ACleanSettingsFile_FollowsWindows_AndAStoredLanguageIsSelected()
    {
        using (SettingsWindow following = Make())
        {
            Assert.Equal("Windows default (English)", LanguageBox(following).SelectedItem!.ToString());
        }

        using (SettingsWindow chosen = Make(new TraySettings { Language = "es" }))
        {
            Assert.Equal("Español", LanguageBox(chosen).SelectedItem!.ToString());
        }
    }

    [Fact]
    public void ChoosingEspañol_RaisesAChange_ThatSetsTheLanguageAndNothingElse_AndChoosingWindowsDefaultClearsIt()
    {
        var before = new TraySettings
        {
            Notation = KeyNotationStyle.OpenKey,
            ShowCertainty = false,
            AutomaticLightDelay = false,
            LightDelayMilliseconds = 150,
        };
        using SettingsWindow window = Make(before);
        var changes = new List<Func<TraySettings, TraySettings>>();
        window.Changed += (_, change) => changes.Add(change);
        ComboBox box = LanguageBox(window);

        box.SelectedIndex = 2;
        Assert.Single(changes);
        Assert.Equal(before with { Language = "es" }, changes[0](before));

        box.SelectedIndex = 0;
        Assert.Equal(2, changes.Count);
        Assert.Equal((before with { Language = "es" }) with { Language = null }, changes[1](before with { Language = "es" }));
    }

    [Fact]
    public void SyncFrom_MovesTheBox_WithoutRaisingAChange()
    {
        using SettingsWindow window = Make();
        int raised = 0;
        window.Changed += (_, _) => raised++;

        window.SyncFrom(new TraySettings { Language = "es" }, startWithWindows: false);

        Assert.Equal("Español", LanguageBox(window).SelectedItem!.ToString());
        Assert.Equal(0, raised);

        window.SyncFrom(new TraySettings(), startWithWindows: false);

        Assert.Equal("Windows default (English)", LanguageBox(window).SelectedItem!.ToString());
        Assert.Equal(0, raised);
    }

    [Fact]
    public void AfterTheLanguageChanges_TheBoxIsNamedAndFilledInTheNewOne_AndKeepsWhatWasChosen()
    {
        using SettingsWindow window = Make(new TraySettings { Language = "es" });

        using (LanguageScope.Use(UiLanguage.Spanish))
        {
            int raised = 0;
            window.Changed += (_, _) => raised++;
            window.ApplyText();

            ComboBox box = LanguageBox(window);
            Assert.Equal("Idioma", box.AccessibleName);
            // each language's name for itself is not translated
            Assert.Equal(["Predeterminado de Windows (English)", "English", "Español"], Items(box));
            Assert.Equal("Español", box.SelectedItem!.ToString());
            Assert.Equal(0, raised);      // refilling the box is not the person choosing
        }
    }
}
