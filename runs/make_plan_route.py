"""Writes route scripts that follow the graph's own optimal plan for every profile.

The plan comes from the console tool (build it first):

    dotnet build bench/RouteGraphBench.csproj -c Release

Edges on flat floor, jumps and ledge grabs are turned into commands one by one: every jump is held for the number
of frames the model chose (a low step gets a short press), plank corners are cut where the plan cuts them, and flat
stretches use the move the plan picked (walk, slide, slide hop, slide-jump run). The gate way of a stage is a chain
of ability moves and comes from a hand-written block, started at the first edge of that chain.
usage: python runs/make_plan_route.py [P0 P1 ...]      (default: all seven)
"""
import os, subprocess, sys

HERE = os.path.dirname(os.path.abspath(__file__))
TOOL = os.path.join(HERE, "..", "bench", "RouteGraphBench.csproj")
# Slide 1, WallKick 2, AirBackflip 4, SlideJump 8, WallRide 16, GroundPound 32
MASK = {"P0": 0, "P1": 1, "P2": 3, "P3": 35, "P4": 43, "P5": 59, "P6": 63}

GATE1 = """# ---- Stage 1, gate way: slide jump -> wall ride -> wall-run jump -> kick off the south wall -> wall ride -> hub 1
dir 1 0.08
hold ride
press slide
wait sliding 0.5
frames 5
press jump
wait air 0.5
release slide
wait wallrun 1.5
release jump
dir 1 0
wait x>10.2 2.0
press jump
dir 1 -1
wait z<-0.75 1.0
release jump
frames 1
tap jump
dir 1 1
wait wallrun 1.2
dir 1 0
wait !wallrun 3.0
release all
dir 1 0
wait ground 2.0
expect y>@hub1-0.2
mark hub1
cam chase -1.5 3 -10
"""

# Out of the landing of stage 1, still running: the pound stops the run dead just short of the ledge.
GATE2_RUNNING = """# ---- Stage 2, gate way: pound jump onto the ledge, slide under the slab, slide jump with an air kick onto hub 2
press jump
release jump
stop
tap slide
"""
GATE2_STANDING = """# ---- Stage 2, gate way: pound jump onto the ledge, slide under the slab, slide jump with an air kick onto hub 2
cam chase -1.5 3 -10
aim @hub1_mid+0.3,0,0
wait dist<0.2 3.0
press jump
release jump
stop
tap slide
"""
GATE2_REST = """wait pound 0.5
wait !pound 2.0
wait y>@s2_l0_1_pound-0.7 1.5
aim @s2_l0_1_pound+1.0,0,0
wait ground y>@s2_l0_1_pound-0.2 2.0
aim @hub2
press slide
wait sliding 0.5
wait x>@s2_l0_2_run-0.2 1.5
press jump
wait air 0.5
release slide
release jump
wait vy<0 y<@hub2+0.25 1.5
tap jump
wait x>@hub2-1.5 2.0
stop
wait ground 2.0
release all
expect y>@hub2-0.2 x>@hub2-0.3
mark hub2
"""

GATE3 = """# ---- Stage 3, gate way: doorway, three kicks up the shaft, terrace, pound jump onto hub 3
cam chase -1.5 3 -10
goto @s3_l0_1_run 0.25
dir -1 0
frames 2
press jump
wait air vy<0.6 1.0
release jump
frames 1
tap jump
dir 1 0
wait x>@s3_l0_1_run+0.55 t>0.2 1.2
tap jump
dir -1 0
wait x<@s3_l0_1_run-0.55 t>0.2 1.2
tap jump
dir 1 0
wait ground y>@s3_l0_2_shaft-0.2 2.5
dir 1 0
wait x>@s3_l0_3_run-0.45 2.0
press jump
release jump
stop
tap slide
wait pound 0.5
wait !pound 2.0
wait y>@hub3-0.7 1.5
aim @hub4
wait ground y>@hub3-0.2 2.0
mark hub3
"""

GATE4_KICKS = """# ---- Stage 4, gate way: slide under the low door, kick the cliff, kick the door wall, onto hub 4
cam chase 1.2 3 -10
aim @hub4
wait x>@hub3+0.4 z<0.4 z>-0.4 3.0
press slide
wait sliding 1.0
wait !sliding x>@s4_l0_1_door-0.9 3.0
release slide
dir 1 0
wait ground 1.0
press jump
wait air vy<0.6 1.0
release jump
frames 1
tap jump
dir -1 0
wait x<@s4_l0_1_door-0.55 t>0.2 1.2
tap jump
dir 1 0
wait ground y>@hub4-0.2 2.5
mark hub4
"""

GATE4_BACKFLIP = """# ---- Stage 4, gate way: slide under the low door, kick the cliff, air backflip back over it (no second kick)
cam chase 1.2 3 -10
aim @hub4
wait x>@hub3+0.4 z<0.4 z>-0.4 3.0
press slide
wait sliding 1.0
wait !sliding x>@s4_l0_1_door-0.9 3.0
release slide
dir 1 0
wait ground 1.0
press jump
wait air vy<0.6 1.0
release jump
frames 1
tap jump
wait kicks>0 x<@s4_l0_1_door-0.15 1.2
hold slide
frames 1
tap jump
release slide
dir 1 0
wait ground y>@hub4-0.2 2.5
expect kicks<2
mark hub4
"""

GATE5_DOOR = """# ---- Stage 5, gate way: slide under the low door
cam chase 1.2 3 -10
aim @goal
wait x>@hub4+0.4 z<0.4 z>-0.4 3.0
press slide
wait sliding 1.0
wait !sliding x>@s5_l0_1_door-2.5 3.0
release slide
aim @s5_l0_2_pad
wait ground x>@s5_l0_1_door+0.5 2.0
"""

FLAT = {"Walk": "", "Slide": " slide", "SlideHop": " hop", "SlideJumpRun": " dash"}


def jump(dst, hold):
    lines = [f"aim @{dst}", "press jump"]
    if hold > 0:
        lines += [f"frames {hold - 1}", "release jump", "wait air 0.5"]
    else:
        lines.append("wait air 0.5")
    lines += ["wait vy<0 1.5", "wait ground 2.0"]
    if hold == 0:
        lines.append("release jump")
    lines.append(f"expect y>@{dst}-0.3")
    return lines


def build(profile):
    out = subprocess.run(["dotnet", "run", "--project", TOOL, "-c", "Release", "--no-build", "--", "plan", profile],
                         capture_output=True, text=True, check=True).stdout
    edges = [line.split("\t") for line in out.splitlines() if line.count("\t") == 7]
    if not edges:
        sys.exit("no plan: build the tool first (dotnet build -c Release)")
    lines = [f"# {profile} on the real character, following the optimal plan of the graph ({len(edges)} edges).",
             f"abilities {MASK[profile]}", "tp @start", "cam chase -6.5 4.2 -0.4", "frames 40", "mark start", ""]
    i, previous, after_gate1 = 0, None, False
    while i < len(edges):
        action, src, dst, horiz, rise, seconds, hold, low = edges[i]
        hold = int(hold)
        note = f"# {action} {src} -> {dst}  ({horiz} m, {float(rise):+.2f} m, {seconds} s in the graph)"

        if src == "start" and action == "SlideJump":                      # stage 1 gate, to hub1
            lines.append(GATE1)
            while edges[i][2] != "hub1":
                i += 1
            i += 1
            previous, after_gate1 = "gate", True
            continue
        if dst == "s2_l0_1_pound" or (after_gate1 and src == "hub1" and dst == "hub1_mid"):   # stage 2 gate, to hub2
            lines.append((GATE2_RUNNING if after_gate1 else GATE2_STANDING) + GATE2_REST)
            while edges[i][2] != "hub2":
                i += 1
            i += 1
            previous, after_gate1 = "gate", False
            continue
        if dst == "s3_l0_1_run":                                           # stage 3 gate, to hub3
            lines.append(GATE3)
            while edges[i][2] != "hub3":
                i += 1
            i += 1
            previous = "gate"
            continue
        if dst == "s4_l0_1_door":                                          # stage 4 gate, to hub4
            backflip = any(e[0] == "WallKickBackflip" for e in edges)
            lines.append(GATE4_BACKFLIP if backflip else GATE4_KICKS)
            while edges[i][2] != "hub4":
                i += 1
            i += 1
            previous = "gate"
            continue
        if dst == "s5_l0_1_door":                                          # stage 5 gate: the door; its jumps follow as edges
            lines.append(GATE5_DOOR)
            i += 1
            previous = "door"
            continue

        if dst.startswith("s4_l1_1"):
            lines.append("cam chase -2 4 9")
        if dst.startswith("s5_l1_1"):
            lines.append("cam chase -2 4 -9")
        lines.append(note)
        if action in FLAT:
            # After a gate the character stands on the hub: the short walk to its plank anchor is part of the next move.
            lines.append(f"goto @{dst}{FLAT[action]}")
        elif action == "Jump":
            if previous in ("Jump", "LedgeGrab"):
                lines.append(f"goto @{src} 0.45")  # the landing spot of the move before varies
            lines += jump(dst, hold)
        elif action == "LedgeGrab":
            lines += [f"aim @{dst}", f"wait x>@{src}+0.85 3.0", "press jump", "wait ledge 1.5", "release jump", "frames 2",
                      "press jump", "wait !ledge 1.0", "wait vy<0 1.5", "release jump", f"wait ground y>@{dst}-0.25 2.0"]
        else:
            sys.exit(f"{profile}: edge {action} {src} -> {dst} has no command")
        if dst.endswith("_mid"):
            lines.append(f"mark {dst[:-4]}")
        if dst == "goal":
            lines.append("mark goal")
        previous = action
        i += 1

    lines += ["release all", "stop", "frames 40", ""]
    path = os.path.join(HERE, f"{profile.lower()}-plan.run.txt")
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(lines))
    print("wrote", path)


for name in ([a.upper() for a in sys.argv[1:]] or list(MASK)):
    if name not in MASK:
        sys.exit("unknown profile " + name)
    build(name)
