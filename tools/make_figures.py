"""Draw the README figures from the numbers in docs/benchmark-results.md and the recorded runs.

Usage: python tools/make_figures.py   (writes docs/figures/*.png)
"""
from pathlib import Path

import matplotlib

matplotlib.use("Agg")
import matplotlib.pyplot as plt  # noqa: E402

OUT = Path(__file__).resolve().parent.parent / "docs" / "figures"
OUT.mkdir(parents=True, exist_ok=True)

SURFACE, INK, INK2, GRID = "#fcfcfb", "#0b0b0b", "#52514e", "#e4e3df"
BLUE, ORANGE = "#2a78d6", "#eb6834"  # validated pair (categorical slots 1 and 2)
plt.rcParams.update({
    "figure.facecolor": SURFACE, "axes.facecolor": SURFACE, "axes.edgecolor": GRID,
    "axes.labelcolor": INK2, "xtick.color": INK2, "ytick.color": INK2, "text.color": INK,
    "axes.grid": True, "grid.color": GRID, "grid.linewidth": 0.8, "axes.axisbelow": True,
    "axes.spines.top": False, "axes.spines.right": False, "font.size": 10,
})

PROFILES = ["P0", "P1", "P2", "P3", "P4", "P5", "P6"]
ABILITY = ["none", "+Slide", "+WallKick", "+PoundJump", "+SlideJump", "+WallRide", "+Backflip"]
GRAPH = [42.40, 29.21, 27.74, 23.14, 20.72, 17.67, 17.06]   # benchmark section 3
REAL = [42.43, 30.20, 28.22, 22.37, 19.00, 14.60, 14.47]    # goal - start in runs/results/P<n>-result.txt
ROUTES = [32, 40, 80, 160, 200, 300, 300]
PLANS = [32, 1_294_704, 1_438_560, 1_598_400, 2_530_800, 2_671_400, 2_938_540]
NODES = [50, 100, 250, 500]
DIJ_EXP, AST_EXP = [26.5, 42.3, 95.4, 264.7], [17.0, 24.1, 51.9, 149.6]
DIJ_MS, AST_MS = [0.0217, 0.0298, 0.0774, 0.1659], [0.0624, 0.0925, 0.1321, 0.1741]
labels = [f"{p}\n{a}" for p, a in zip(PROFILES, ABILITY)]

# 1. Graph optimum vs recorded run
fig, ax = plt.subplots(figsize=(8.6, 3.9))
x = range(len(PROFILES))
w = 0.38
ax.bar([i - w / 2 - 0.01 for i in x], GRAPH, w, color=BLUE, label="Graph optimum (Dijkstra)")
ax.bar([i + w / 2 + 0.01 for i in x], REAL, w, color=ORANGE, label="Recorded run in Unity")
for i in (0, 3, 5):
    ax.annotate(f"{GRAPH[i]:.1f}", (i - w / 2, GRAPH[i]), ha="center", va="bottom", fontsize=8.5, color=INK2,
                xytext=(0, 2), textcoords="offset points")
    ax.annotate(f"{REAL[i]:.1f}", (i + w / 2, REAL[i]), ha="center", va="bottom", fontsize=8.5, color=INK2,
                xytext=(0, 2), textcoords="offset points")
ax.set_xticks(list(x), labels, fontsize=8.5)
ax.set_ylabel("Start to summit (s)")
ax.set_title("Each ability shortens the climb; from P3 on the real run beats the model", loc="left", fontsize=11)
ax.legend(frameon=False, loc="upper right")
ax.grid(axis="x", visible=False)
fig.tight_layout()
fig.savefig(OUT / "time-by-profile.png", dpi=180)
plt.close(fig)

# 2. Routes vs plans (log scale)
fig, ax = plt.subplots(figsize=(8.6, 3.6))
ax.plot(PROFILES, PLANS, color=ORANGE, lw=2, marker="o", ms=6, label="Action plans (sequences of edges)")
ax.plot(PROFILES, ROUTES, color=BLUE, lw=2, marker="o", ms=6, label="Routes (sequences of anchors)")
ax.set_yscale("log")
ax.annotate("1,294,704 plans", (1, PLANS[1]), xytext=(6, -14), textcoords="offset points", fontsize=8.5, color=INK2)
ax.annotate("40 routes", (1, ROUTES[1]), xytext=(6, 6), textcoords="offset points", fontsize=8.5, color=INK2)
ax.set_ylabel("Simple paths, start to summit (log)")
ax.set_title("Parallel edges multiply plans: P0→P1 adds 8 routes but 1.3 million plans", loc="left", fontsize=11)
ax.legend(frameon=False, loc="lower right")
fig.tight_layout()
fig.savefig(OUT / "routes-vs-plans.png", dpi=180)
plt.close(fig)

# 3. Scalability: two panels, one measure each (no dual axis)
fig, (a1, a2) = plt.subplots(1, 2, figsize=(8.6, 3.5))
for ax, (d, a, ylabel, title) in zip(
        (a1, a2),
        ((DIJ_EXP, AST_EXP, "Nodes settled per query (mean)", "A* settles 36–46% fewer nodes"),
         (DIJ_MS, AST_MS, "Time per query, median (ms)", "…but is not faster at this scale"))):
    ax.plot(NODES, d, color=BLUE, lw=2, marker="o", ms=6, label="Dijkstra")
    ax.plot(NODES, a, color=ORANGE, lw=2, marker="o", ms=6, label="A*")
    ax.set_xlabel("Graph size (nodes)")
    ax.set_ylabel(ylabel)
    ax.set_title(title, loc="left", fontsize=10.5)
    ax.set_xticks(NODES)
a1.legend(frameon=False, loc="upper left")
fig.tight_layout()
fig.savefig(OUT / "scalability.png", dpi=180)
plt.close(fig)
print(sorted(p.name for p in OUT.glob("*.png")))
