# Recording the other side of a call

**First, tell the people on the call that you're recording it.** Where you or they are, recording a call may need
everyone's consent, not just yours; when in doubt, ask, and stop if anyone says no. Ollo doesn't tell anyone for you
(the Mac app reminds you once, before your first recording).

**In the Mac app you don't need BlackHole.** Choose **Everything this Mac plays** for "Other people on a call" (it's
the default there): the app records what the Mac plays, apart from Ollo itself, through a Core Audio tap (macOS
14.4 or later). macOS asks once for "System Audio Recording Only". That records **everything the Mac plays**, not
just the call: other apps, videos and notification sounds are in the recording and the transcript too, so quiet them
while you record. You hear the call as usual; wear headphones so the others don't reach your microphone too. BlackHole still works in the app, and is the way in a browser:

The page records two inputs at once: your microphone, and what your call app plays. macOS has no built-in way to
capture another app's sound, so you install **BlackHole 2ch**, a free, open-source virtual audio device, and send the
call's sound to your speakers and to BlackHole at the same time. It is a macOS audio driver, so it runs on your Mac,
not in Docker. BlackHole is GPL-3.0 and comes from its own project: you install it yourself, and Ollo never
includes it in the app or its disk image.

1. **Install it.** `brew install blackhole-2ch`, or the installer from
   [existential.audio](https://existential.audio/blackhole/). If it doesn't show up afterwards, run
   `sudo killall coreaudiod` or restart the Mac.
2. **Make a Multi-Output Device.** Open **Audio MIDI Setup** (Applications → Utilities), click **+**, choose
   **Create Multi-Output Device**, and tick your headphones or speakers and **BlackHole 2ch**. Put your headphones or
   speakers first, and tick **Drift Correction** on BlackHole.
3. **In your call app** (Zoom, Teams, Meet, Discord…), set the **output** to that Multi-Output Device. Your
   microphone stays the input.
4. **On the Ollo page, under Record ▾:** **Your mic** is your microphone, recorded on the left channel and labelled
   "You". **The call** is **BlackHole 2ch**.

The volume keys don't control a Multi-Output Device, so set the volume in the call app.

## If the call is silent

- "The call" must be **BlackHole 2ch**, not the Multi-Output Device. Choosing the Multi-Output Device records silence;
  the page warns you if you pick it.
- Your call app's output must be the Multi-Output Device. The page says so if it has heard nothing from the call after
  20 seconds.
