<p align="center"><img src="assets/banner.svg" alt="Middle Click Fix: a retro terminal showing the middle button changing from Win+L to a normal middle click" width="100%"></p>

# Middle Click Fix

**Does pressing your mouse wheel lock your PC?** On some cheap gaming mice the middle button is set to send **Win+L**, the Windows lock shortcut. The maker's software that could change it is often no longer available.

This small Windows tool changes the setting **inside the mouse**. You run it once. After that the mouse works on any PC, with nothing installed or left running.

```text
+----------------------------------------------------------------+
|  WORKS WITH                                                    |
+----------------------------------------------------------------+
|  USB ID ........ VID 30FA / PID 1340                           |
|  Shows up as ... "USB GAMING MOUSE", maker "INSTANT"           |
|  Chip .......... Instant Microelectronics A804F                |
|  System ........ Windows 10 or 11                              |
|  Tested on ..... one unbranded mouse, Windows 11               |
+----------------------------------------------------------------+
```

The same USB ID has been reported on the **Marvo M355** and the **Battletron 3207136**. Neither has been tested with this tool.

## 1. Is it my mouse?

Run this in PowerShell with the mouse plugged in:

```powershell
Get-PnpDevice -PresentOnly | Where-Object InstanceId -match 'VID_30FA' | Select-Object InstanceId
```

- **`VID_30FA&PID_1340`**: this tool is for you.
- **`VID_30FA` with another PID**: a related mouse, but not supported. The tool will not send it anything.
- **Nothing**: a different mouse. This tool can't help.

## 2. Run it

1. On this page choose **Code > Download ZIP**, then extract the ZIP.
2. Double-click **`START.cmd`**. Administrator rights are not needed.
3. Press **1** to check. If your mouse has this fault you will see:

```text
  Button memory : 21 2D 23 2F 27 06 20 20
  Middle button : 2D = Lock PC (Win+L)
```

4. Press **2**, read the warning, and type `FIX`.
5. Try the middle button. Then unplug the mouse, plug it back in and try again.

```text
+--------------------------------------------------------------+
|   [1]  CHECK    read the mouse, change nothing               |
|   [2]  FIX      make the middle button click again           |
|   [3]  RESTORE  put the original setting back                |
|   [4]  RECORD   see what every button sends                  |
|   [Q]  QUIT                                                  |
+--------------------------------------------------------------+
```

## 3. Read this first

> **WARNING: this writes to your mouse's memory, at your own risk.**
> There is no known factory reset. A failed write could leave the mouse not working properly.
> Keep it plugged in while writing, and have a touchpad or spare mouse ready.

To keep the risk low, the tool:

- changes **only** the middle button, never another setting
- saves a backup in the `backups` folder before writing
- refuses to write if the USB ID or the button layout isn't what it expects
- reads the result back, and tries to restore the original if it is wrong

## 4. Problems

| What you see | What to do |
| --- | --- |
| `No supported mouse found` | Check the USB ID in step 1. Try another USB port. |
| `not laid out as expected` | Your mouse uses another layout. Nothing was written. Please open an issue. |
| Already a middle click, but the PC still locks | Use **4** to record what the mouse sends. Other mouse software may be the cause. |
| Windows warns about `START.cmd` | Windows does this for downloaded scripts. Read the code first: it is short. |

If your mouse has a different ID or different codes, open an issue with the output of **1** and **4**.

## 5. How it works

The mouse holds eight button settings. The second one is the middle button:

```text
BEFORE   21 [2D] 23 2F 27 06 20 20     2D = lock PC
AFTER    21 [22] 23 2F 27 06 20 20     22 = middle click
```

| Code | Action | Known from |
| --- | --- | --- |
| `21` `22` `23` | Left, middle, right click | Tested on a real mouse |
| `27` | Show desktop (Win+D) | Seen on a real mouse |
| `2D` | Lock PC (Win+L) | Seen on a real mouse |
| `24` `25` | Back, forward | Other projects, not tested here |

<details>
<summary><b>Protocol notes for developers</b></summary>

Settings use 8-byte HID feature reports with report ID `07`, on interface 1, collection 4 (usage page `FF01`). Button settings are in block `08`. `ii` is the byte number 0-7, `bb` the block and `vv` the value.

```text
READ     07 18 05 ii bb 00 00 07    then get report 07: the value is byte 1
END      07 18 00 00 00 00 00 00

LOAD     07 18 03 ii 08 00 vv 07    repeat for all 8 bytes
SAVE     07 18 09 00 08 00 00 07
FINISH   07 18 00 00 08 00 00 00
         07 18 10 00 00 00 00 00
END      07 18 00 00 00 00 00 00
```

What the `10` command does is unknown. It is sent because M355 Studio sends it.

Code: [`src/InstantMouse.cs`](src/InstantMouse.cs). Tests use a simulated mouse, so they are safe to run:

```powershell
powershell -ExecutionPolicy Bypass -File tests\Test-InstantMouse.ps1
```

</details>

## Credits

The protocol was first worked out by these projects. This tool's code was written separately.

- [M355 Studio](https://github.com/RD7Void/M355-Studio) for the read and write commands
- [Instant A704F Mouse Utilities](https://github.com/AmberIsFrozen/Instant-A704F-Mouse-Utilities) for the action codes, and [issue #4](https://github.com/AmberIsFrozen/Instant-A704F-Mouse-Utilities/issues/4) for identifying the A804F chip

Not affiliated with Instant Microelectronics or any mouse brand. [MIT License](LICENSE).

```text
READY.
_
```
