# Recorded runs of the real character

The "Recorded run" column of the main README comes from these files. Each profile's optimal plan was turned into an input script, the script drove the real character in the Unity demo, and the demo wrote a result file.

```
dotnet build bench/RouteGraphBench.csproj -c Release
python runs/make_plan_route.py          # graph optimum -> runs/p<n>-plan.run.txt
(Unity demo plays p<n>-plan.run.txt)    # -> runs/results/P<n>-result.txt
```

`make_plan_route.py` asks the benchmark for each profile's Dijkstra plan (`-- plan P<n>`) and writes one input command per edge. The stage gates are chains of ability moves, so they come from hand-written blocks inside the script. Running it on this repository reproduces the committed `p<n>-plan.run.txt` byte for byte. The Unity scene, the character and the script player are part of a larger game project and are not included, so the last step cannot be rerun from this repository.

## Result files

`runs/results/P<n>-result.txt` is the file the demo wrote after playing `p<n>-plan.run.txt` (7 December 2026). The demo recorded these same runs to video.

- `PASS script complete` means that every `wait` condition in the script was met before its timeout.
- `marks` gives the simulation time at each `mark` command of the script. The character stands still for one second before `start`. A hub that appears twice has two `mark` commands in the script.
- `frames` counts the frames played at 30 frames per second, including that first second and the frames after the goal.
- **Recorded run = goal − start.**

| Profile | Script | start (s) | goal (s) | Recorded run (s) | Graph optimum (s) |
| --- | --- | ---: | ---: | ---: | ---: |
| P0 | `p0-plan.run.txt` | 1.000 | 43.433 | 42.43 | 42.40 |
| P1 | `p1-plan.run.txt` | 1.000 | 31.200 | 30.20 | 29.21 |
| P2 | `p2-plan.run.txt` | 1.000 | 29.217 | 28.22 | 27.74 |
| P3 | `p3-plan.run.txt` | 1.000 | 23.367 | 22.37 | 23.14 |
| P4 | `p4-plan.run.txt` | 1.000 | 20.000 | 19.00 | 20.72 |
| P5 | `p5-plan.run.txt` | 1.000 | 15.600 | 14.60 | 17.67 |
| P6 | `p6-plan.run.txt` | 1.000 | 15.467 | 14.47 | 17.06 |

Each profile was played once by a script, not by a human player.

## Other scripts

- `p<n>.run.txt`, `p5-full.run.txt` and `p6-full.run.txt` are hand-written routes from before the plan scripts existed.
- `s<n>.run.txt` tries out a single stage.
- `lab-*.run.txt` measures single moves on the real controller. Examples are the running jump for different lengths of the button press (`lab-jump-hold`), the air backflip (`lab-backflip`) and the check that only a slide jump with an air kick crosses the stage-2 gap (`lab-gap*`).

These scripts were used to tune the edge model. None of the reported times comes from them.
