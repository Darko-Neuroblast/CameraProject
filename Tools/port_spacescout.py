"""Copies Space Scout's game scene, its system objects' dependencies and its scripts into HandHunt, keeping GUIDs.

usage: python -I port_spacescout.py <space scout project> <handhunt project> [--apply]
"""
import os, re, sys, shutil

src_root, dst_root = sys.argv[1], sys.argv[2]
apply = "--apply" in sys.argv
SRC = os.path.join(src_root, "Assets")
DST = os.path.join(dst_root, "Assets")

TEXT_EXT = {".unity", ".prefab", ".asset", ".mat", ".controller", ".anim", ".overrideController", ".shadergraph",
            ".shadersubgraph", ".spriteatlas", ".mixer", ".physicsMaterial2D", ".playable", ".signal", ".guiskin", ".fontsettings"}
GUID_RE = re.compile(r"guid:\s*([0-9a-f]{32})|\"guid\"\s*:\s*\"([0-9a-f]{32})\"|\\\"guid\\\"\s*:\s*\\\"([0-9a-f]{32})\\\"")

# Excluded: Neuroblast-SDK-only scripts (menu UI, audio settings page, controller test) and editor/notification extras.
SKIP_SCRIPTS = {"Scripts/SDK/SpaceSettingsAudio.cs", "Scripts/Managers/UiManagerMenu.cs", "Scripts/ControlTest.cs"}
WHOLE_FOLDERS = ["Scripts", "TextMesh Pro", "BroAudio"]
SKIP_PREFIXES = ["BroAudio/Samples", "BroAudio/Documentation"]

guid_to_path = {}
for dirpath, _, files in os.walk(SRC):
    for f in files:
        if f.endswith(".meta"):
            p = os.path.join(dirpath, f)
            m = re.search(r"guid: ([0-9a-f]{32})", open(p, encoding="utf-8", errors="ignore").read(4000))
            if m:
                guid_to_path[m.group(1)] = os.path.relpath(p[:-5], SRC).replace("\\", "/")

def refs_in(text):
    return {g for t in GUID_RE.findall(text) for g in t if g}

def system_object_text(scene_path, object_names):
    """YAML documents of the named root GameObjects (and their components) in a scene."""
    txt = open(scene_path, encoding="utf-8", errors="ignore").read()
    docs = re.split(r"(?=\n--- !u!)", txt)
    go_ids = set()
    for d in docs:
        m = re.match(r"\n--- !u!1 &(\d+)", d)
        if m and re.search(r"m_Name: (.*)", d) and re.search(r"m_Name: (.*)", d).group(1).strip() in object_names:
            go_ids.add(m.group(1))
    return "".join(d for d in docs if any(f"m_GameObject: {{fileID: {g}}}" in d for g in go_ids))

needed = set()
queue = []
def add(rel):
    if rel in needed or any(rel.startswith(p) for p in SKIP_PREFIXES) or rel in SKIP_SCRIPTS:
        return
    needed.add(rel)
    queue.append(rel)

add("Scenes/GameScene.unity")
add("Scenes/MainMenu.unity")  # copied temporarily; the editor merge step takes its system objects and deletes it
for folder in WHOLE_FOLDERS:
    for dirpath, _, files in os.walk(os.path.join(SRC, folder)):
        for f in files:
            if not f.endswith(".meta"):
                add(os.path.relpath(os.path.join(dirpath, f), SRC).replace("\\", "/"))

menu_systems = system_object_text(os.path.join(SRC, "Scenes/MainMenu.unity"), {"GameManager", "Settings", "GlobalTimer", "SoundManager"})
while queue:
    rel = queue.pop()
    path = os.path.join(SRC, rel)
    if not os.path.isfile(path):
        continue
    ext = os.path.splitext(rel)[1]
    if rel == "Scenes/MainMenu.unity":
        text = menu_systems  # only follow what the system objects use
    elif ext in TEXT_EXT:
        text = open(path, encoding="utf-8", errors="ignore").read()
    else:
        continue
    for g in refs_in(text):
        if g in guid_to_path:
            add(guid_to_path[g])

def dest(rel):
    if rel.startswith("TextMesh Pro/") or rel.startswith("BroAudio/"):
        return os.path.join(DST, rel)
    return os.path.join(DST, "SpaceScout", rel)

# GUID collisions with what HandHunt already has.
dst_guids = {}
for dirpath, _, files in os.walk(DST):
    for f in files:
        if f.endswith(".meta"):
            p = os.path.join(dirpath, f)
            m = re.search(r"guid: ([0-9a-f]{32})", open(p, encoding="utf-8", errors="ignore").read(4000))
            if m:
                dst_guids[m.group(1)] = p
collisions = []
size = 0
by_top = {}
for rel in sorted(needed):
    meta = os.path.join(SRC, rel + ".meta")
    g = re.search(r"guid: ([0-9a-f]{32})", open(meta, encoding="utf-8", errors="ignore").read(4000)).group(1)
    if g in dst_guids and os.path.normcase(dst_guids[g]) != os.path.normcase(dest(rel) + ".meta"):
        collisions.append((rel, dst_guids[g]))
    s = os.path.getsize(os.path.join(SRC, rel))
    size += s
    top = rel.split("/")[0]
    by_top[top] = by_top.get(top, 0) + 1

print(f"{len(needed)} files, {size / 1048576:.1f} MB")
for k, v in sorted(by_top.items(), key=lambda x: -x[1]):
    print(f"  {k}: {v}")
print("GUID collisions:", collisions if collisions else "none")

if apply:
    if collisions:
        sys.exit("refusing to copy with GUID collisions")
    copied = 0
    for rel in sorted(needed):
        d = dest(rel)
        os.makedirs(os.path.dirname(d), exist_ok=True)
        shutil.copy2(os.path.join(SRC, rel), d)
        shutil.copy2(os.path.join(SRC, rel + ".meta"), d + ".meta")
        # folder metas along the way keep folder GUIDs stable
        folder = os.path.dirname(rel)
        while folder:
            fm = os.path.join(SRC, folder + ".meta")
            dm = os.path.dirname(dest(folder + "/x")) + ".meta"
            if os.path.isfile(fm) and not os.path.exists(dm):
                shutil.copy2(fm, dm)
            folder = os.path.dirname(folder)
        copied += 1
    print("copied", copied)
