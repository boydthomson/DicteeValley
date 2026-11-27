#!/usr/bin/env python3
"""Dev-only: drive Stardew Valley + SMAPI through the Dictée Valley "definition of done" checks.

Needs the TestHarness mod deployed (cd tools/TestHarness && dotnet build -p:EnableModDeploy=true).
Usage: ingame_check.py <phase> <save-folder-name> <screenshot-dir>     phase = gate | sameday | badfiles
The game is never saved (no sleeping), so the save file is not modified.
"""
import os, re, subprocess, sys, time, pathlib

GAME = pathlib.Path.home() / ".steam/steam/steamapps/common/Stardew Valley"
MOD = GAME / "Mods/DicteeValley"
LOG = pathlib.Path.home() / ".config/StardewValley/ErrorLogs/SMAPI-latest.txt"
phase, save, shots = sys.argv[1], sys.argv[2], pathlib.Path(sys.argv[3])
shots.mkdir(parents=True, exist_ok=True)
results = []


def log_text():
    try:
        return LOG.read_text(encoding="utf-8", errors="replace")
    except FileNotFoundError:
        return ""


def wait_for(pattern, timeout=60, start=0):
    """Wait until the SMAPI log (from offset start) matches; return the match or None."""
    end = time.time() + timeout
    while time.time() < end:
        m = re.search(pattern, log_text()[start:])
        if m:
            return m
        time.sleep(0.2)
    return None


def send(proc, cmd, pause=0.35):
    proc.stdin.write((cmd + "\n").encode("utf-8"))
    proc.stdin.flush()
    time.sleep(pause)


def state(proc):
    start = len(log_text())
    send(proc, "th_state")
    m = wait_for(r"\[TH\] state (.*)", 10, start)
    return m.group(1) if m else "?"


def check(name, ok, detail=""):
    results.append((name, bool(ok)))
    print(("PASS  " if ok else "FAIL  ") + name + (("  — " + detail) if detail else ""), flush=True)


def launch(with_save=True):
    env = dict(os.environ)
    if with_save:
        env["TH_SAVE"] = save
    else:
        env.pop("TH_SAVE", None)
    if LOG.exists():
        LOG.unlink()
    return subprocess.Popen([str(GAME / "StardewModdingAPI")], cwd=GAME, env=env, stdin=subprocess.PIPE,
                            stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)


def quit_game(proc):
    try:
        send(proc, "th_quit")
        proc.wait(timeout=30)
    except Exception:
        proc.kill()


def last_asking(start=0):
    found = re.findall(r'Asking (.+?): "(.*?)" \(expected "(.*?)"\)', log_text()[start:])
    return found[-1] if found else None


if phase == "gate":
    proc = launch()
    try:
        check("mod loaded", wait_for(r"Dictée Valley loaded", 90))
        check("gate required on a new real day", wait_for(r"practice REQUIRED", 120))
        check("practice menu opened by the gate", wait_for(r"Practice session started \(daily gate\)", 30))
        time.sleep(1)
        st = state(proc)
        check("menu is up and refuses to close", "menu=PracticeMenu" in st and "readyToClose=False" in st, st)
        time0 = re.search(r"time=(\d+)", st).group(1)
        send(proc, f"th_shot {shots}/1_first_question.png")

        for key in ("Escape", "E", "F4"):
            send(proc, f"th_key {key}")
        st = state(proc)
        check("Escape / menu key do not close it", "menu=PracticeMenu" in st, st)
        send(proc, "th_exitmenu", 1.0)
        st = state(proc)
        check("forced exitActiveMenu is undone (menu re-opened)", "menu=PracticeMenu" in st and wait_for(r"re-opening it", 5), st)

        first = True
        handled = None
        deadline = time.time() + 180
        while time.time() < deadline and not re.search(r"Practice completed", log_text()):
            asking = last_asking()
            marker = (len(re.findall(r"Asking ", log_text())), asking)
            if asking is None or marker == handled:
                time.sleep(0.2)
                continue
            handled = marker
            qid, prompt, expected = asking
            time.sleep(1.0)  # let the "Bravo" pause finish
            if qid.startswith("lcw:") and not re.search(r"Retype OK for " + re.escape(qid) + r"[^\n]*\n[^\n]*$", log_text()):
                time.sleep(0.8)  # the word must have been visible for a moment before Enter may hide it
                send(proc, f"th_shot {shots}/lcw_showing.png")
                hide_from = len(log_text())
                send(proc, "th_key Enter", 0.2)  # "J'ai mémorisé": hide the word early
                wait_for(r"Word hidden", 8, hide_from)  # worst case the 4 s timer hides it
                time.sleep(0.3)
                send(proc, f"th_shot {shots}/lcw_hidden.png")
            if first:
                first = False
                wrong = expected.replace("é", "e").replace("è", "e").replace("ê", "e").replace("à", "a").replace("ç", "c")
                if wrong == expected:
                    wrong = expected + "x"
                send(proc, "th_key Enter", 0.4)  # empty answer: must not count
                send(proc, f"th_type {wrong}")
                send(proc, f"th_shot {shots}/2_typed.png")
                send(proc, "th_key Enter", 0.5)
                send(proc, f"th_shot {shots}/3_miss_correction.png")
                send(proc, "th_type nimporte quoi")
                send(proc, "th_key Enter", 0.5)
                check("a bad retype keeps asking", wait_for(r"Retype of .* still wrong", 5))
                send(proc, f"th_type {expected}")
                send(proc, "th_key Enter", 0.5)
                check("retyping the correction requeues the item", wait_for(r"Retype OK", 5))
            else:
                send(proc, f"th_type {expected}")
                send(proc, "th_key Enter", 0.3)

        check("session completed after 10 correct answers", wait_for(r"Practice completed: 10 correct, 1 miss", 5))
        time.sleep(1.2)
        send(proc, f"th_shot {shots}/4_summary.png")
        st = state(proc)
        check("summary screen still up until acknowledged", "menu=PracticeMenu" in st, st)
        send(proc, "th_key Enter", 1.0)
        st = state(proc)
        check("game continues after the summary", "menu=null" in st and "playerFree=True" in st, st)
        check("reward given", wait_for(r"Reward: 250g", 2))
        # An unfocused game runs at roughly half speed, so allow well over one 7-second clock tick.
        for _ in range(8):
            time.sleep(4)
            st = state(proc)
            if f"time={time0}" not in st:
                break
        check("clock was paused during the quiz and runs afterwards", f"time={time0}" not in st and int(time0) == 600, f"start {time0}, now {st}")
        check("parent log written", (MOD / "progress.log").exists() and (MOD / "progress.json").exists())
    finally:
        quit_game(proc)

elif phase == "sameday":
    proc = launch()
    try:
        check("second load, same day: practice not required", wait_for(r"practice not required", 120))
        time.sleep(3)
        st = state(proc)
        check("no menu on the second load", "menu=null" in st, st)

        # New week's file, dropped in while the game is running.
        (MOD / "words/2026-11-25.txt").write_text("mots:\nun hibou/des hiboux, un bijou/des bijoux, un chou/des choux\nverbes futur: aller, chanter\n", encoding="utf-8")
        start = len(log_text())
        send(proc, "dictee_check", 1.0)
        check("new file is used with no rebuild or restart", wait_for(r"File used: 2026-11-25\.txt", 5, start))
        check("missing conjugation reported", wait_for(r"no conjugation data for chanter \(futur simple\)", 5, start))
        start = len(log_text())
        send(proc, "dictee_start", 1.0)
        check("questions come from the new file", wait_for(r"Question pool: \d+ from 2026-11-25\.txt", 5, start))
        send(proc, f"th_shot {shots}/5_extra_practice.png")
        send(proc, "th_key Escape", 1.0)
        st = state(proc)
        check("extra (non-gated) practice can be left with Escape", "menu=null" in st, st)

        # Malformed newest file while running.
        (MOD / "words/2026-11-26.txt").write_bytes(bytes([0, 1, 2, 255, 254, 0, 216, 0, 13, 10, 7, 7]))
        start = len(log_text())
        send(proc, "dictee_check", 1.0)
        check("malformed file: clear error", wait_for(r"ERROR.*2026-11-26\.txt.*empty or unreadable", 5, start) or wait_for(r"2026-11-26\.txt.*is empty or unreadable", 5, start))
        check("malformed file: falls back to previous week", wait_for(r"File used: 2026-11-25\.txt", 5, start))

        # Parent bypass with the real key combination.
        send(proc, "dictee_reset")
        start = len(log_text())
        send(proc, "dictee_start gate", 1.0)
        send(proc, "th_key Escape", 0.5)
        st = state(proc)
        check("gated session from console cannot be escaped", "menu=PracticeMenu" in st, st)
        wid = subprocess.run(["xdotool", "search", "--name", "Stardew Valley"], capture_output=True, text=True).stdout.split()
        if wid:
            subprocess.run(["xdotool", "windowactivate", wid[-1]])
            time.sleep(0.5)
            subprocess.run(["xdotool", "keydown", "Control_L", "keydown", "Shift_L", "key", "F9", "keyup", "Shift_L", "keyup", "Control_L"])
        check("parent bypass key closes the menu and is logged", wait_for(r"PARENT BYPASS", 8, start))
        time.sleep(0.5)
        st = state(proc)
        check("game continues after bypass", "menu=null" in st, st)
        time.sleep(9)  # window is focused here, so the in-game clock must be running again
        st = state(proc)
        check("in-game clock runs after the gate is released", re.search(r"time=(\d+)", st) and int(re.search(r"time=(\d+)", st).group(1)) > 600, st)
        check("bypass recorded in the parent log", "BYPASSED" in (MOD / "progress.log").read_text(encoding="utf-8"))
    finally:
        quit_game(proc)

elif phase == "badfiles":
    (MOD / "config.json").write_text("{ this is : not json ", encoding="utf-8")
    proc = launch(with_save=False)
    try:
        check("game still loads with malformed config + malformed word file", wait_for(r"Dictée Valley loaded", 90))
        check("malformed config.json: clear error, defaults used", wait_for(r"config\.json could not be read", 5))
        check("malformed word file at launch: clear error", wait_for(r"2026-11-26\.txt.*empty or unreadable", 30))
        check("fallback list in use at launch", wait_for(r"File used: 2026-11-25\.txt", 5))
        time.sleep(6)
        st = state(proc)
        check("title screen reached", "menu=TitleMenu" in st, st)
    finally:
        quit_game(proc)

elif phase == "bypass":
    proc = launch()
    try:
        check("gate opens after dictee_reset", wait_for(r"Practice session started \(daily gate\)", 150))
        time.sleep(1)
        start = len(log_text())
        wid = subprocess.run(["xdotool", "search", "--name", "Stardew Valley"], capture_output=True, text=True).stdout.split()
        if wid:
            subprocess.run(["xdotool", "windowactivate", wid[-1]])
            time.sleep(0.5)
            subprocess.run(["xdotool", "key", "--window", wid[-1], "ctrl+shift+F9"])
            subprocess.run(["xdotool", "key", "ctrl+shift+F9"])
        real_key = wait_for(r"PARENT BYPASS", 6, start)
        print(("PASS  " if real_key else "SKIP  ") + "real Ctrl+Shift+F9 key press (SKIP = the synthetic key press did not reach the game)", flush=True)
        if not real_key:
            send(proc, "dictee_bypass", 1.0)
        check("bypass closes the menu and is logged", wait_for(r"PARENT BYPASS", 5, start))
        time.sleep(0.5)
        st = state(proc)
        check("game continues after bypass", "menu=null" in st and "playerFree=True" in st, st)
        check("bypass recorded in the parent log", "BYPASSED" in (MOD / "progress.log").read_text(encoding="utf-8"))
        active = subprocess.run(["xdotool", "getactivewindow"], capture_output=True, text=True).stdout.strip()
        if wid and active == wid[-1]:
            time.sleep(9)
            st = state(proc)
            check("in-game clock runs after the gate is released", int(re.search(r"time=(\d+)", st).group(1)) > 600, st)
        else:
            print("SKIP  in-game clock check (game window is not focused, so the game auto-pauses)", flush=True)
    finally:
        quit_game(proc)

elif phase == "missions":
    proc = launch()
    try:
        check("gate runs in in-game-day mode", wait_for(r"Gate check: mode=InGameDay.*REQUIRED", 150))
        check("gate opened", wait_for(r"Practice session started \(daily gate\)", 30))
        time.sleep(1)
        send(proc, "dictee_bypass", 1.5)
        money0 = int(re.search(r"money=(-?\d+)", state(proc)).group(1))
        start = len(log_text())
        send(proc, "debug warp SeedShop", 4)
        check("Pierre offers a mission in his shop", wait_for(r"Pierre offers a mission", 10, start))
        st = state(proc)
        check("offer is a question dialogue", "menu=DialogueBox" in st, st)
        send(proc, f"th_shot {shots}/6_mission_offer.png")
        send(proc, "th_answer oui", 1.5)
        check("accepting starts the mission", wait_for(r"Practice session started \(Pierre mission\): 5 correct", 10, start))
        time.sleep(0.8)
        send(proc, f"th_shot {shots}/7_mission_question.png")

        handled = None
        deadline = time.time() + 120
        while time.time() < deadline and not re.search(r"Pierre mission completed", log_text()[start:]):
            asking = last_asking(start)
            marker = (len(re.findall(r"Asking ", log_text())), asking)
            if asking is None or marker == handled:
                time.sleep(0.2)
                continue
            handled = marker
            qid, prompt, expected = asking
            time.sleep(1.0)
            if qid.startswith("lcw:"):
                time.sleep(0.8)
                hide_from = len(log_text())
                send(proc, "th_key Enter", 0.2)
                wait_for(r"Word hidden", 8, hide_from)
                time.sleep(0.3)
            send(proc, f"th_type {expected}")
            send(proc, "th_key Enter", 0.3)

        check("mission completed after 5 correct answers", wait_for(r"Pierre mission completed: 5 correct, 0 miss", 5, start))
        check("gift item given", wait_for(r"Reward item: ", 3, start))
        check("perfect run gives a second (bonus) item", len(re.findall(r"Reward item: ", log_text()[start:])) == 2)
        time.sleep(1.2)
        send(proc, f"th_shot {shots}/8_mission_summary.png")
        send(proc, "th_key Enter", 1.5)
        st = state(proc)
        money1 = int(re.search(r"money=(-?\d+)", st).group(1))
        check("500 gold paid", money1 - money0 == 500, f"{money0} -> {money1}")
        # Gifts may open an item menu if the inventory is full; close whatever is up before moving on.
        send(proc, "th_exitmenu", 0.5)
        start = len(log_text())
        send(proc, "debug warp Town", 4)
        print("      after warp to Town:", state(proc), flush=True)
        send(proc, "debug warp SeedShop", 4)
        print("      after warp to SeedShop:", state(proc), flush=True)
        check("no second offer the same in-game day", wait_for(r"Entered Pierre's shop: 0 mission\(s\) left", 8, start) and not re.search(r"Pierre offers a mission", log_text()[start:]))
        check("mission recorded in the parent log", "PIERRE MISSION" in (MOD / "progress.log").read_text(encoding="utf-8"))
    finally:
        quit_game(proc)

failed = [name for name, ok in results if not ok]
print(f"\n{len(results) - len(failed)}/{len(results)} checks passed" + (f"; FAILED: {failed}" if failed else ""))
sys.exit(1 if failed else 0)
