TrayKey {VERSION}
=====================

Shows the musical key and tempo (BPM) of whatever your PC is playing - Spotify, YouTube,
a DJ app, anything - live, in the notification area. It runs on this PC alone: no account,
no cloud, nothing sent anywhere.


Starting it
-----------

  Run TrayKey.exe. A short welcome window opens the first time: what the app does, where
  its icon is, its shortcuts and how keys are written. Settings can show it again.

  Windows may say "Windows protected your PC", because the app is not signed with a paid
  certificate. Choose "More info", then "Run anyway". (On a PC with Smart App Control turned
  on, Windows does not allow unsigned apps at all.)

  Windows 11 puts a new tray icon in the ^ overflow by the clock. Drag it onto the taskbar to
  keep it in sight. Click it for the panel; right-click it for the menu.

  Keep this folder together: the app needs everything in it, and the models (the key,
  the chords and the beat) are in the models folder. Put it in a folder of its own, not
  loose in Downloads.


Using it
--------

  Play some music. A first guess of the key appears within about three seconds and of the
  BPM within about six, and a settled key within about twenty. The panel also shows the
  keys that mix well, the notes heard, and the
  last 20 tracks your player named (click one to copy it). While the panel is open, the light
  on the key tile pulses with the beat.

  Settings (right-click the icon): how keys are written (Camelot, Open Key or musical
  names), a BPM range, what the panel shows (how sure the key is, the notes, the
  animation and what the light follows, with a delay for Bluetooth headphones), start with
  Windows, and two hotkeys of your choosing - one shows the panel, one copies the key and BPM.

  If the panel says "Can't hear" a player, the player is sending its sound somewhere this
  app cannot hear it: another output device, exclusive mode, or protected audio. It listens
  to Windows' default output.


What it keeps
-------------

  Settings and a small log (never song titles) in %LOCALAPPDATA%\TrayKey. The menu's
  "Copy diagnostics" puts what a bug report needs on the clipboard.


Removing it
-----------

  Installed with the setup: Settings > Apps > Installed apps > TrayKey > Uninstall.
  It asks whether to keep your settings and the small log (Keep is the default); a silent
  uninstall always keeps them.
  The portable ZIP: quit it from its menu, turn off "Start with Windows" if you turned it
  on, and delete the folder. Either way, delete %LOCALAPPDATA%\TrayKey to remove its
  settings and log too.


Licences
--------

  TrayKey is free software under the GNU General Public License, version 3 or (at your
  option) any later version, with additional permissions (LICENSE.txt and
  LICENSE-EXCEPTION.txt). It comes with NO WARRANTY, to the extent the law allows. The
  components it is built on and its models are listed with their own licences in
  THIRD-PARTY-NOTICES.txt and in the models folder. The models are TrayKey's own
  key networks, S-KEY, by Deezer Research, and madmom's key, chord and beat networks, by
  the Institute of Computational Perception, JKU Linz.

  madmom's networks are licensed for non-commercial use only (CC BY-NC-SA 4.0), so those
  files may not be used commercially. Deezer has said since October 2026 that S-KEY's
  weights are for non-commercial research only. TrayKey runs without either. If you
  change TrayKey and pass it on, please give your copy another name: the licence covers
  the code, not the name.


Source code
-----------

  The source of this version is TrayKey-{VERSION}-source.zip, beside the download you got
  this from, and the tag v{VERSION} at the address below. It includes the scripts that
  build this copy and the installer. The source of each library inside this copy is at
  the address THIRD-PARTY-NOTICES.txt gives for it, at the version it names.

  https://github.com/pjyema/TrayKey
