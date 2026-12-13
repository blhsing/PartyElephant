# One-off baker: packs the CC0 ambientCG surface sets into three layered atlases (albedo, normal, ORM) as PNG, 4 x 2 slices of
# 1024 px. Godot imports each as a CompressedTexture2DArray (BPTC, mipmaps) through the .import files beside them
# (importer 2d_array_texture, slices 4 x 2). Usage (from the repo root):
#   Godot --headless --path game --script res://../tools/godot/bake_rally_surfaces.gd -- <srcDir>
# srcDir holds one folder per set (e.g. Snow006/Snow006_1K-JPG_Color.jpg ...). Layer order is LAYERS below and
# must match rally_surf.gdshaderinc and RallySurfaces.cs.
extends SceneTree

const LAYERS := ["Snow006", "Snow013", "Ice002", "WoodFloor043", "PavingStones152", "DiamondPlate008A", "Cork003", "Asphalt033"]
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
	var albedo := Image.create(SIZE * 4, SIZE * 2, false, Image.FORMAT_RGBA8)
	var normal := Image.create(SIZE * 4, SIZE * 2, false, Image.FORMAT_RGBA8)
	var orm := Image.create(SIZE * 4, SIZE * 2, false, Image.FORMAT_RGBA8)
	for i in LAYERS.size():
		var id: String = LAYERS[i]
		var c := _load(dir, id, "Color"); c.convert(Image.FORMAT_RGBA8)
		var n := _load(dir, id, "NormalGL"); n.convert(Image.FORMAT_RGBA8)
		var r := _load(dir, id, "Roughness"); r.convert(Image.FORMAT_L8)
		var ao := _load(dir, id, "AmbientOcclusion")
		var mt := _load(dir, id, "Metalness")
		if ao != null: ao.convert(Image.FORMAT_L8)
		if mt != null: mt.convert(Image.FORMAT_L8)
		var o := Image.create(SIZE, SIZE, false, Image.FORMAT_RGBA8)
		for y in SIZE:
			for x in SIZE:
				var a := 1.0 if ao == null else ao.get_pixel(x, y).r
				var m := 0.0 if mt == null else mt.get_pixel(x, y).r
				o.set_pixel(x, y, Color(a, r.get_pixel(x, y).r, m, 1.0))
		var at := Vector2i((i % 4) * SIZE, (i / 4) * SIZE)
		albedo.blit_rect(c, Rect2i(0, 0, SIZE, SIZE), at)
		normal.blit_rect(n, Rect2i(0, 0, SIZE, SIZE), at)
		orm.blit_rect(o, Rect2i(0, 0, SIZE, SIZE), at)
		print("packed ", id)
	print("albedo ", albedo.save_webp(out_dir + "surf_albedo.webp", true, 0.9))
	print("normal ", normal.save_webp(out_dir + "surf_normal.webp", true, 0.95))
	print("orm ", orm.save_webp(out_dir + "surf_orm.webp", true, 0.9))
	quit()
