# Blender tools

**Pinned version: Blender 5.3** (`C:\Program Files\Blender Foundation\Blender 5.3\blender.exe`, the owner's PC). Run every tool headless:

    blender -b --factory-startup -P <tool>.py -- <arguments>

Blender 5.0 removed the legacy Action API (`action.fcurves`, `action.groups`, `id_root`) and `bone.select`. A tool that reads or writes keys uses `keyframe_insert` / `frame_set`, or the channelbag API (`action_get_channelbag_for_slot`, `action_ensure_channelbag_for_slot`) and `PoseBone.select`. Checked on 2026-11-30: no tool in this folder uses the removed calls; `fp_hold.py`, `vm_assemble.py`, `vm_inspect.py`, `vm_rounds.py`, `vm_debrand.py` and `fp_rig_audit.py` ran on 5.3.

First-person tools (weapons stream): `fp_rig_audit.py` (rig audit of the first-person packages, writes `fp_rig_audit/`), `fp_hold.py` (re-holds a package's clips), `vm_assemble.py` (builds a viewmodel FBX from a package and a gun), `vm_rounds.py` (cartridges for the revolver's chambers), `vm_inspect.py` (renders a model with back faces culled, as Unity draws it), `vm_debrand.py` (paints maker marks out of textures, configs in `vm_debrand/`).
