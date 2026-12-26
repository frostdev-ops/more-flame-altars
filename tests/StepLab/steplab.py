#!/usr/bin/env python3
# SPDX-License-Identifier: MIT
"""Drives StepLab (tests/StepLab) on a lab server: a new world, a bot player, the measurements, a stop with a snapshot on
its way, a second start. Both packages lie in <kiln-out>/mods/_payload:
    tools/run lab <kiln worktree> --name <n> --kiln-out <dir> --no-start --mod mods/tests/labbot-test --timeout 900 \
      --boot-timeout 420 --out <dir> -- python3 -I -c "$(cat steplab.py)"
Ends by itself; "RESULT passed" and exit 0 when both starts said DONE, nothing was lost and no error is in the log."""
import json, os, re, shutil, subprocess, sys, time
from pathlib import Path

sys.path.insert(0, str(Path.cwd() / "tools/labbot"))
import labbot  # noqa: E402

lab, out = Path(os.environ["KILN_LAB_DIR"]), Path(os.environ["KILN_LAB_OUT"])
ctl, port = os.environ["KILN_LAB_CTL"], int(os.environ["KILN_LAB_PORT"])
out.mkdir(parents=True, exist_ok=True)
klog, code = lab / "kiln/logs/kiln.log", lab / "kiln/state/exit-code.txt"
bad = []


def say(*a):
    line = " ".join(str(x) for x in a)
    print(line, flush=True)
    with open(out / "summary.txt", "a") as f:
        f.write(line + "\n")


def lines():
    try:
        return klog.read_text(errors="replace").splitlines()
    except OSError:
        return []


shown = 0


def wait(pattern, seconds):
    global shown
    end = time.time() + seconds
    while time.time() < end:
        ls = lines()
        own = [l[l.index("STEPLAB"):] for l in ls if "STEPLAB" in l]
        for l in own[shown:]:
            print("  ..", l, flush=True)
        shown = max(shown, len(own))
        for l in ls:
            if re.search(pattern, l):
                return l
            if "STEPLAB FAIL" in l:
                return None
        if code.exists() and code.read_text().strip():
            return None
        time.sleep(0.2)
    return None


def start():
    global shown
    shown = 0
    code.unlink(missing_ok=True)
    if klog.exists():
        klog.unlink()
    subprocess.run([ctl, "start"])


def stop(n):
    t = time.time()
    subprocess.run([ctl, "stop"])
    for _ in range(60):
        if code.exists() and code.read_text().strip():
            break
        time.sleep(0.25)
    ls = lines()
    (out / f"start{n}.log").write_text("\n".join(ls) + "\n")
    rc = code.read_text().strip() if code.exists() else "none"
    say(f"start {n}: stopped in {time.time() - t:.1f} s, exit code {rc}")
    if rc != "0":
        bad.append(f"start {n}: exit code {rc}")
    for l in ls:
        if "STEPLAB" in l:
            say("  " + l[l.index("STEPLAB"):])
        elif l.startswith("[E ") or re.search(r"[1-9]\d* faulted|handler.*faulted", l):
            bad.append(f"start {n}: {l[:300]}")
        elif "terrain snapshot" in l:
            say("  " + l[:240])
    bad.extend(f"start {n}: {l}" for l in ls if "STEPLAB LOST" in l or "STEPLAB FAIL" in l)


packages = sorted((Path(os.environ["KILN_OUT"]) / "mods/_payload").glob("*.kiln"))
say("packages:", *(p.name for p in packages))
(lab / "kiln/mods").mkdir(parents=True, exist_ok=True)
for p in packages:
    shutil.copy2(p, lab / "kiln/mods" / p.name)
if len(packages) != 2:
    sys.exit("RESULT failed: the mod's package and StepLab's belong in <kiln-out>/mods/_payload")

cfg = lab / "kiln/config/more-flame-altars.json"
cfg.parent.mkdir(parents=True, exist_ok=True)
cfg.write_text(json.dumps({"altars": 128, "beyondSixteen": True, "mergeBases": True}))
start()
if wait(r"labbot-test: control channel", 420):
    for _ in range(60):
        try:
            bot = labbot.Lab(port).spawn("Bot Alder", timeout=180)
            break
        except (labbot.LabBotError, OSError):
            time.sleep(1)
    if not wait(r"STEPLAB start", 120):
        bad.append("StepLab did not start")
    elif not wait(r"STEPLAB DONE first", 600):
        bad.append("start 1 did not end")
else:
    bad.append("start 1 did not come up")
stop(1)
if not bad:
    start()
    if not wait(r"STEPLAB DONE second", 700):
        bad.append("start 2 did not end")
    stop(2)
say("RESULT", "failed: " + " | ".join(bad)[:1500] if bad else "passed")
sys.exit(1 if bad else 0)
