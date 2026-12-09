// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

using System.Runtime.InteropServices;

namespace TrayKey.Tray.Tests;

/// <summary>The window that hears of a file from another copy of the app, and the way the other copy tells it. Everything runs in this process:
/// a message sent to a window of the calling thread is handled at once, as one from another process is, and no tray is started.</summary>
[Collection(WindowsCollection.Name)]
public sealed class FileOpenWindowTests : IDisposable
{
    private const int WmCopyData = 0x004A;
    private const int Signature = 0x4B46;

    private readonly string folder = Path.Combine(Path.GetTempPath(), "kft-receive-" + Guid.NewGuid().ToString("N"));
    private readonly string caption = "TrayKey.FileOpen.Test." + Guid.NewGuid().ToString("N");
    private readonly List<string> opened = [];
    private readonly List<string> log = [];
    private readonly FileOpenWindow receiver;

    public FileOpenWindowTests()
    {
        Directory.CreateDirectory(folder);
        receiver = new FileOpenWindow(caption, opened.Add, (category, message) => log.Add($"{category}: {message}"));
    }

    public void Dispose()
    {
        receiver.Dispose();
        Directory.Delete(folder, recursive: true);
    }

    private string Song(string name = "Strobe.wav")
    {
        string path = Path.Combine(folder, name);
        File.WriteAllBytes(path, [0]);
        return path;
    }

    /// <summary>Sends <c>WM_COPYDATA</c> the way another copy does: a structure and a buffer in memory that belongs to the sender.</summary>
    private IntPtr SendRaw(nint signature, string text, int? byteCount = null)
    {
        IntPtr buffer = Marshal.StringToHGlobalUni(text);
        IntPtr structure = Marshal.AllocHGlobal(Marshal.SizeOf<User32.CopyData>());
        try
        {
            var data = new User32.CopyData { Data = signature, Size = (uint)(byteCount ?? (text.Length * 2)), Pointer = buffer };
            Marshal.StructureToPtr(data, structure, false);
            return User32.SendMessage(receiver.Handle, WmCopyData, IntPtr.Zero, structure);
        }
        finally
        {
            Marshal.FreeHGlobal(structure);
            Marshal.FreeHGlobal(buffer);
        }
    }

    private static void Pump()
    {
        for (int i = 0; i < 20; i++)
        {
            Application.DoEvents();
            Thread.Sleep(5);
        }
    }

    [Fact]
    public void ASongSentByTheForwarder_IsOpened_OnceTheMessageIsDoneWith()
    {
        string path = Song();

        bool sent = FileOpenForwarder.TrySend(caption, path);

        Assert.True(sent);
        Assert.Empty(opened);          // posted, not run inside the message: a dialog there would hold the other copy's call
        Pump();
        Assert.Equal([path], opened);
    }

    [Fact]
    public void WithNoReceiverOfThatName_TheForwarderSaysSo()
    {
        Assert.False(FileOpenForwarder.TrySend("TrayKey.FileOpen.Test.nobody" + Guid.NewGuid().ToString("N"), Song()));
    }

    [Fact]
    public void AMessageWithAnotherSignature_IsIgnored()
    {
        SendRaw(0x1234, Song());
        Pump();

        Assert.Empty(opened);
    }

    [Fact]
    public void APayloadOverThe32767CharacterLimit_IsIgnored()
    {
        string path = Song();
        SendRaw(Signature, path + new string('x', 40000));
        Pump();

        Assert.Empty(opened);
    }

    [Fact]
    public void AnEmptyPayload_AndAHalfCharacter_AreIgnored()
    {
        SendRaw(Signature, string.Empty);
        SendRaw(Signature, "ab", byteCount: 3);
        Pump();

        Assert.Empty(opened);
    }

    [Theory]
    [InlineData("missing.wav")]
    [InlineData("notes.txt")]
    public void APathThatIsNotASong_IsRefused_AndTheLogSaysSoWithoutIt(string name)
    {
        string path = Path.Combine(folder, name);
        if (name == "notes.txt")
        {
            File.WriteAllBytes(path, [0]);
        }

        SendRaw(Signature, path);
        Pump();

        Assert.Empty(opened);
        Assert.Equal(["analysis: a file to open was refused"], log);
    }

    [Fact]
    public void ARelativePath_IsRefused()
    {
        SendRaw(Signature, "Strobe.wav");
        Pump();

        Assert.Empty(opened);
        Assert.Single(log);
    }

    [Fact]
    public void TheAnswerIsOne_ForASongThatWillBeOpened_AndZeroForOneThatWillNot()
    {
        Assert.Equal(1, (int)SendRaw(Signature, Song()));
        Assert.Equal(0, (int)SendRaw(Signature, Path.Combine(folder, "missing.wav")));
        Pump();
    }
}
