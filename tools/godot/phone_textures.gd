# Half-size copies of the shared CC0 model textures for the phones' full 3D views (web/play/js/models3d.js, docs/PHONE_MODELS.md):
# game/assets/minigames/rally/textures/lib/*.jpg|png (1024 px) -> textures/lib_512/ (512 px at most, Lanczos; jpg quality 0.86, png kept png).
# The folder holds a .gdignore so Godot does not import it (the TV never uses it). Re-run after textures/lib changes; it skips files that are newer.
# Usage (from the repo root; any empty folder as the project, so the game project is not scanned):
#   Godot_console.exe --headless --path <emptyDir> --script <repo>/tools/godot/phone_textures.gd -- <repo>/game/assets/minigames/rally/textures
extends SceneTree

const MAX := 512

func _init() -> void:
	var root: String = OS.get_cmdline_user_args()[0]
	var src := root.path_join("lib")
	var dst := root.path_join("lib_512")
	DirAccess.make_dir_recursive_absolute(dst)
	var ign := dst.path_join(".gdignore")
	if not FileAccess.file_exists(ign):
		FileAccess.open(ign, FileAccess.WRITE).store_string("")
	var made := 0
	var kept := 0
	for f in DirAccess.get_files_at(src):
		var ext := f.get_extension().to_lower()
		if ext != "jpg" and ext != "png":
			continue
		var out := dst.path_join(f)
		if FileAccess.file_exists(out) and FileAccess.get_modified_time(out) >= FileAccess.get_modified_time(src.path_join(f)):
			kept += 1
			continue
		var img := Image.load_from_file(src.path_join(f))
		if img == null:
			push_error("cannot read " + f)
			continue
		var w := img.get_width()
		var h := img.get_height()
		if max(w, h) > MAX:
			var k := float(MAX) / float(max(w, h))
			img.resize(maxi(1, roundi(w * k)), maxi(1, roundi(h * k)), Image.INTERPOLATE_LANCZOS)
		var err := img.save_png(out) if ext == "png" else img.save_jpg(out, 0.86)
		if err != OK:
			push_error("cannot write " + out)
			continue
		made += 1
	print("phone textures: %d written, %d up to date -> %s" % [made, kept, dst])
	quit()
