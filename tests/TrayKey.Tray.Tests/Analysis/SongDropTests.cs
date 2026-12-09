// SPDX-FileCopyrightText: 2026 TrayKey contributors
// SPDX-License-Identifier: GPL-3.0-or-later
// With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

namespace TrayKey.Tray.Tests.Analysis;

public sealed class SongDropTests
{
    [Fact]
    public void OneSupportedFile_IsASong_AnythingElseIsNot()
    {
        string folder = Path.Combine(Path.GetTempPath(), "kft-songdrop-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            string song = Path.Combine(folder, "Strobe.flac"), notes = Path.Combine(folder, "notes.txt");
            File.WriteAllBytes(song, [0]);
            File.WriteAllBytes(notes, [0]);

            Assert.Equal(song, SongDrop.OneSong(new DataObject(DataFormats.FileDrop, new[] { song })));
            Assert.Equal(DragDropEffects.Copy, SongDrop.EffectFor(new DataObject(DataFormats.FileDrop, new[] { song })));
            Assert.Null(SongDrop.OneSong(new DataObject(DataFormats.FileDrop, new[] { notes })));
            Assert.Null(SongDrop.OneSong(new DataObject(DataFormats.FileDrop, new[] { song, song })));
            Assert.Null(SongDrop.OneSong(new DataObject(DataFormats.Text, song)));
            Assert.Null(SongDrop.OneSong(null));
            Assert.Equal(DragDropEffects.None, SongDrop.EffectFor(new DataObject(DataFormats.Text, song)));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
