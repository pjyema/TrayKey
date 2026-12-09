// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests;

/// <summary>A song dropped on the open panel: the panel is a drop target on the tray's kind of thread, and hands a song on.</summary>
[Collection(WindowsCollection.Name)]
public class PanelDropTests
{
    [Fact]
    public void APinnedPanel_IsADropTarget()
    {
        nint registered = 0;
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                using InfoPanel panel = OffScreen.Panel(pinned: true);
                registered = User32.GetProp(panel.Handle, "OleDropTargetInterface");
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(failure);
        Assert.NotEqual(0, registered);
    }

    [Fact]
    public void ADroppedSong_IsHandedOn_AndAnythingElseIsLetGo()
    {
        string path = Path.Combine(Path.GetTempPath(), "kft-paneldrop-" + Guid.NewGuid().ToString("N") + ".wav");
        File.WriteAllBytes(path, [0]);
        try
        {
            using InfoPanel panel = OffScreen.Panel(pinned: true);
            var dropped = new List<string>();
            panel.SongDropped += (_, file) => dropped.Add(file);

            panel.DropFiles(new DataObject(DataFormats.FileDrop, new[] { path }));
            panel.DropFiles(new DataObject(DataFormats.Text, path));

            Assert.Equal([path], dropped);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void WithoutTheSongAnalyser_APanelTakesNoSong()
    {
        string path = Path.Combine(Path.GetTempPath(), "kft-paneldrop-" + Guid.NewGuid().ToString("N") + ".wav");
        File.WriteAllBytes(path, [0]);
        try
        {
            using InfoPanel panel = OffScreen.Panel(pinned: true);
            panel.AcceptsSongs = false;
            var dropped = new List<string>();
            panel.SongDropped += (_, file) => dropped.Add(file);

            panel.DropFiles(new DataObject(DataFormats.FileDrop, new[] { path }));

            Assert.Empty(dropped);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
