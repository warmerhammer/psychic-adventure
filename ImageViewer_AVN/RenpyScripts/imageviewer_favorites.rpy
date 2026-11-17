# imageviewer_favorites.rpy
# Installed into the game's game/ folder by Image Viewer, only after the player allows Saved Scenes.
#
# 1. Stamps every save the player makes with the current label and time (inside the save's "json" entry),
#    so Image Viewer can show where in the story each saved scene is.
# 2. Lets Image Viewer load a saved scene from its library through a small file-based command bridge:
#      <game>/imageviewer/command.json   written by the app, consumed by the game
#      <game>/imageviewer/result.json    written by the game, read by the app
#    Command: {"id": "...", "op": "load", "file": "C:/.../SavedScenes/<game>/1-3_1739912345000.save"}

init -10 python:
    import os as _iv_os
    import json as _iv_json
    import time as _iv_timemod
    import shutil as _iv_shutil
    import renpy as _iv_rp

    _iv_dir = _iv_os.path.join(config.basedir, "imageviewer")
    _iv_cmd = _iv_os.path.join(_iv_dir, "command.json")
    _iv_res = _iv_os.path.join(_iv_dir, "result.json")
    _iv_load_slot = "iv_scene"  # one reusable slot; doesn't match page-slot names, so it never shows in the save menu

    try:
        _iv_os.makedirs(_iv_dir)
    except OSError:
        pass

    # Ren'Py's config object raises a plain Exception (not AttributeError) for unknown variables,
    # so hasattr() blows up under Python 3. Probe safely instead.
    def _iv_config_has(name):
        try:
            getattr(config, name)
            return True
        except Exception:
            return False

    # ---- remember the current label ----
    store._iv_last_label = None

    def _iv_on_label(label, abnormal):
        store._iv_last_label = label

    if _iv_config_has("label_callbacks"):
        config.label_callbacks.append(_iv_on_label)
    else:  # older Ren'Py: single callback slot
        _iv_prev_cb = config.label_callback
        def _iv_chain(label, abnormal):
            _iv_on_label(label, abnormal)
            if _iv_prev_cb:
                _iv_prev_cb(label, abnormal)
        config.label_callback = _iv_chain

    # ---- stamp every save ----
    def _iv_save_json(d):
        d["_iv_label"] = store._iv_last_label
        d["_iv_time"] = _iv_timemod.time()

    if _iv_config_has("save_json_callbacks"):
        config.save_json_callbacks.append(_iv_save_json)

    # ---- load bridge ----
    # Exceptions Ren'Py uses for control flow (load/restart); must not be swallowed.
    _iv_control_exc = getattr(renpy.game, "CONTROL_EXCEPTIONS", None) or tuple(
        getattr(renpy.game, n) for n in (
            "RestartContext", "RestartTopContext", "FullRestartException", "UtterRestartException",
            "QuitException", "JumpException", "JumpOutException", "CallException")
        if hasattr(renpy.game, n))

    def _iv_atomic_write(path, data):
        tmp = path + ".tmp"
        with open(tmp, "w") as f:
            _iv_json.dump(data, f)
        try:
            _iv_os.replace(tmp, path)          # Python 3 (Ren'Py 8): atomic
        except AttributeError:             # Python 2 (Ren'Py 7)
            if _iv_os.path.exists(path):
                _iv_os.remove(path)
            _iv_os.rename(tmp, path)

    def _iv_do_load(src, req_id):
        if not src or not _iv_os.path.exists(src):
            _iv_atomic_write(_iv_res, {"id": req_id, "ok": False, "error": "Saved scene file not found."})
            return

        suffix = getattr(_iv_rp, "savegame_suffix", "-LT1.save")
        dest = _iv_os.path.join(config.gamedir, "saves", _iv_load_slot + suffix)
        _iv_shutil.copyfile(src, dest)

        try:
            _iv_rp.loadsave.location.scan()  # make Ren'Py notice the file we just copied in
        except Exception:
            pass

        if not renpy.can_load(_iv_load_slot):
            _iv_atomic_write(_iv_res, {"id": req_id, "ok": False,
                                       "error": "This game couldn't read the saved scene (it may be from another version)."})
            return

        # Report first: renpy.load() never returns, it restarts into the saved state.
        _iv_atomic_write(_iv_res, {"id": req_id, "ok": True})
        renpy.load(_iv_load_slot)

    def _iv_poll():
        if not _iv_os.path.exists(_iv_cmd):
            return
        try:
            with open(_iv_cmd) as f:
                cmd = _iv_json.load(f)
            _iv_os.remove(_iv_cmd)
        except Exception:
            return                          # half-written or locked; try next tick

        req_id = cmd.get("id")
        try:
            if cmd.get("op") == "load":
                _iv_do_load(cmd.get("file"), req_id)
            else:
                _iv_atomic_write(_iv_res, {"id": req_id, "ok": False, "error": "Unknown op"})
        except _iv_control_exc:
            raise                           # let load's restart propagate
        except Exception as e:
            _iv_atomic_write(_iv_res, {"id": req_id, "ok": False, "error": repr(e)})

    # Check for commands 4x/second during every interaction, including the main menu.
    config.underlay.append(renpy.display.behavior.Timer(0.25, Function(_iv_poll), repeat=True))
