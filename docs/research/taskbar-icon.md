# The tray icon by the clock

Windows 11 puts a new tray icon in the **^** overflow, and only the person can bring it out. Setup has a box, ticked by default and offered
on Windows 11 only, that keeps TrayKey's icon next to the clock. This page is how it works, what it rests on, and where it stops.

## What it rests on

- **Explorer keeps one entry per icon** under `HKCU\Control Panel\NotifyIconSettings\<id>`. An icon with no GUID, which is what WinForms'
  `NotifyIcon` makes, has `ExecutablePath`, `UID`, `InitialTooltip` and `IconSnapshot`. The subkey name is Explorer's own hash: never compute
  it; find the entry by its values.
- **`IsPromoted` is the switch.** Absent means the person never chose, and the icon sits in the overflow. `1` shows it by the clock, and
  `0` hides it after a choice. Windows' own setting (Personalization > Taskbar > *Other system tray icons*) writes the same value.
- **Explorer applies a change within seconds**, with no restart of Explorer or the app. Deleting the value moves the icon back, and then
  Explorer writes `0` itself.
- **It is per user and needs no administrator rights.**
- **An entry exists only once the icon has appeared**, so nothing can be set at install time on a fresh install.
- **An entry belongs to one exe path.** An update in the same folder keeps the choice. A new folder or a renamed exe starts hidden again.
  Entries for exes that are gone are never cleaned up.
- **`ExecutablePath` is stored literally for a per-user path**, but as a known-folder GUID plus the rest for system folders (Program Files,
  System, Windows).
- **The store is undocumented.** Microsoft documents no API for it, and its guidance is that only the person promotes an icon. TrayKey acts
  only on the person's choice in setup, and if a later Windows ignores or moves the value, the icon simply stays in the overflow.

## How it is built

1. **Setup leaves a request.** With the box ticked, setup writes `%LOCALAPPDATA%\TrayKey\show-tray-icon.request`, holding the full path of the
   exe it installed. If this copy's entry already exists (an update), setup also sets it to `1` at once.
2. **The app carries it out once.** At start, if the request names the app's own exe, it looks for its entry and sets `IsPromoted = 1`. If
   the entry is not there yet, it retries on a one-shot timer at 2, 5, 15, 30 and 60 s, then leaves the request for the next start. Once done,
   it deletes the request. With no request, nothing runs, so idle stays idle. The pure rules are in `TrayIconPromotion`, the registry in
   `NotifyIconStore`, and the driver in `TrayIconPromoter`.
3. **Unticking undoes it.** Setup run interactively with the box unticked deletes any request and sets this copy's entry to `0` if it is
   `1`. A silent update that names no tasks touches nothing.
4. **Uninstalling deletes the request and leaves Explorer's entry**, as Windows does for every program.

The tasks page shows the real state on an update: the box is ticked if this copy's icon is shown, and unticked otherwise.

## Where it stops

- **Windows 10 is not covered.** It keeps tray choices in a different binary store that only takes effect after Explorer restarts, so the
  box is not offered there.
- **The portable ZIP is not covered.** A Settings switch would duplicate Windows' own and could disagree with it. The ZIP's instructions
  still say to drag the icon out.
- **A promotion is not carried over from another path.** An old entry for another folder or exe name is left as it is.
- **A taskbar button was not an option.** It would need a window that stays open, would show the logo rather than the live key, and pinning
  it would start a second copy that the single-instance check turns away.
- **On a managed PC** a policy may hide the notification area entirely. The request then does nothing harmful.
