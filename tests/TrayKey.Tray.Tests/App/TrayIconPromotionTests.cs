// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>The rules for setup's request to show the tray icon by the clock: which of Explorer's entries is this copy's, and what to do now. No
/// registry, no file.</summary>
public sealed class TrayIconPromotionTests
{
    private const string Exe = @"D:\Apps\TrayKey\TrayKey.exe";

    private static string Folder(Environment.SpecialFolder folder) => folder switch
    {
        Environment.SpecialFolder.ProgramFiles => @"C:\Program Files",
        Environment.SpecialFolder.ProgramFilesX86 => @"C:\Program Files (x86)",
        _ => string.Empty,
    };

    private static NotifyIconEntry Entry(string id, string path, int? promoted = null) => new(id, path, promoted);

    [Fact]
    public void APathIsTheSame_WhateverItsCase()
    {
        Assert.True(TrayIconPromotion.SamePath(Exe.ToUpperInvariant(), Exe, Folder));
        Assert.False(TrayIconPromotion.SamePath(@"D:\Downloads\TrayKey\TrayKey.exe", Exe, Folder));
    }

    [Fact]
    public void AKnownFoldersGuidIsReadAsThatFolder()
    {
        const string stored = @"{6D809377-6AF0-444B-8957-A3773F02200E}\TrayKey\TrayKey.exe";
        Assert.True(TrayIconPromotion.SamePath(stored, @"C:\Program Files\TrayKey\TrayKey.exe", Folder));
        Assert.True(TrayIconPromotion.SamePath(stored.ToLowerInvariant(), @"C:\Program Files\TrayKey\TrayKey.exe", Folder));
        Assert.False(TrayIconPromotion.SamePath(stored, @"C:\Program Files (x86)\TrayKey\TrayKey.exe", Folder));
        Assert.True(TrayIconPromotion.SamePath(
            @"{7C5A40EF-A0FB-4BFC-874A-C0F2E0B9FA8E}\TrayKey\TrayKey.exe", @"C:\Program Files (x86)\TrayKey\TrayKey.exe", Folder));
    }

    [Fact]
    public void AnUnknownGuid_OrAFolderThisMachineHasNot_IsNeverAMatch()
    {
        Assert.False(TrayIconPromotion.SamePath(@"{00000000-0000-0000-0000-000000000000}\TrayKey\TrayKey.exe", @"C:\TrayKey\TrayKey.exe", Folder));
        Assert.False(TrayIconPromotion.SamePath(@"{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}\TrayKey.exe", @"TrayKey.exe", Folder));
    }

    [Fact]
    public void NoRequest_OrOneForAnotherCopy_MeansNothing()
    {
        NotifyIconEntry[] entries = [Entry("1", Exe)];
        Assert.Equal(PromotionStep.Nothing, TrayIconPromotion.Next(null, Exe, storeExists: true, entries, Folder));
        Assert.Equal(PromotionStep.Nothing, TrayIconPromotion.Next("  ", Exe, storeExists: true, entries, Folder));
        Assert.Equal(PromotionStep.Nothing, TrayIconPromotion.Next(@"D:\Portable\TrayKey.exe", Exe, storeExists: true, entries, Folder));
    }

    [Fact]
    public void ARequestForThisCopy_IsDroppedWhereWindowsKeepsNoSettings()
    {
        Assert.Equal(PromotionStep.Unsupported, TrayIconPromotion.Next(Exe, Exe, storeExists: false, [], Folder));
    }

    [Fact]
    public void ARequestForThisCopy_WaitsForExplorersEntry_ThenPromotes()
    {
        string request = Exe.ToLowerInvariant() + "\r\n";
        Assert.Equal(PromotionStep.Wait, TrayIconPromotion.Next(request, Exe, storeExists: true, [Entry("9", @"C:\Other\Other.exe")], Folder));
        Assert.Equal(PromotionStep.Promote, TrayIconPromotion.Next(request, Exe, storeExists: true, [Entry("1", Exe, 0)], Folder));
    }

    [Fact]
    public void EveryEntryOfThisCopyIsOurs_AndNoOtherOne()
    {
        NotifyIconEntry[] entries = [Entry("1", Exe), Entry("2", Exe.ToUpperInvariant(), 1), Entry("3", @"C:\Other\TrayKey.exe")];
        Assert.Equal(["1", "2"], TrayIconPromotion.Ours(entries, Exe, Folder).Select(entry => entry.Id));
    }
}
