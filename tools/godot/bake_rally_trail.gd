# One-off baker for the unpaved shortcut surfaces of Jingle Rally: packs two CC0 ambientCG sets into three layered atlases
# (trail_albedo / trail_normal / trail_orm .webp, 2 x 1 slices of 1024 px), imported as CompressedTexture2DArray (BPTC, mipmaps)
# through the .import files beside them (importer 2d_array_texture, slices 2 x 1). Usage (from the repo root):
#   Godot --headless --path game --script res://../tools/godot/bake_rally_trail.gd -- <srcDir>
# srcDir holds one folder per set (e.g. Ground048/Ground048_1K-JPG_Color.jpg ...). Layer order is LAYERS below and must match
# rally_surf.gdshaderinc (layers 9 and 10 of the world shader) and RallySurfaces.cs (Dirt, Gravel).
extends SceneTree

const LAYERS := ["Ground048", "Gravel022"]
const SIZE := 1024

func _load(dir: String, id: String, suffix: String) -> Image:
	var p := "%s/%s/%s_1K-JPG_%s.jpg" % [dir, id, id, suffix]
	if not FileAccess.file_exists(p):
		return null
	var img := Image.load_from_file(p)
	if img.get_width() != SIZE or img.get_height() != SIZE:
		img.resize(SIZE, SIZE, Image.INTERPOLATE_LANCZOS)
	return img

func _init() -> void:
	var dir: String = OS.get_cmdline_user_args()[0]
	var out_dir := ProjectSettings.globalize_path("res://assets/minigames/rally/textures/")
	var n_layers := LAYERS.size()
	var albedo := Image.create(SIZE * n_layers, SIZE, false, Image.FORMAT_RGBA8)
	var normal := Image.create(SIZE * n_layers, SIZE, false, Image.FORMAT_RGBA8)
	var orm := Image.create(SIZE * n_layers, SIZE, false, Image.FORMAT_RGBA8)
	for i in n_layers:
		var id: String = LAYERS[i]
		var c := _load(dir, id, "Color"); c.convert(Image.FORMAT_RGBA8)
		var n := _load(dir, id, "NormalGL"); n.convert(Image.FORMAT_RGBA8)
		var r := _load(dir, id, "Roughness"); r.convert(Image.FORMAT_L8)
		var ao := _load(dir, id, "AmbientOcclusion")
		if ao != null: ao.convert(Image.FORMAT_L8)
		var o := Image.create(SIZE, SIZE, false, Image.FORMAT_RGBA8)
		for y in SIZE:
			for x in SIZE:
				var a := 1.0 if ao == null else ao.get_pixel(x, y).r
				o.set_pixel(x, y, Color(a, r.get_pixel(x, y).r, 0.0, 1.0))
		var at := Vector2i(i * SIZE, 0)
		albedo.blit_rect(c, Rect2i(0, 0, SIZE, SIZE), at)
		normal.blit_rect(n, Rect2i(0, 0, SIZE, SIZE), at)
		orm.blit_rect(o, Rect2i(0, 0, SIZE, SIZE), at)
		print("packed ", id)
	print("albedo ", albedo.save_webp(out_dir + "trail_albedo.webp", true, 0.9))
	print("normal ", normal.save_webp(out_dir + "trail_normal.webp", true, 0.95))
	print("orm ", orm.save_webp(out_dir + "trail_orm.webp", true, 0.9))
	quit()
