# One-off: packs the ambientCG Rock030 set (CC0) into the three single textures used by surf layer 8 (rock):
# rock_d.jpg (albedo), rock_n.jpg (normal GL), rock_orm.jpg (R = AO, G = roughness, B = 0).
#   Godot --headless --path game --script res://../tools/godot/pack_rally_rock.gd -- <dir with Rock030_1K-JPG_*.jpg>
extends SceneTree

func _init() -> void:
	var dir: String = OS.get_cmdline_user_args()[0]
	var out := ProjectSettings.globalize_path("res://assets/minigames/rally/textures/")
	var c := Image.load_from_file(dir + "/Rock030_1K-JPG_Color.jpg"); c.convert(Image.FORMAT_RGB8)
	var n := Image.load_from_file(dir + "/Rock030_1K-JPG_NormalGL.jpg"); n.convert(Image.FORMAT_RGB8)
	var r := Image.load_from_file(dir + "/Rock030_1K-JPG_Roughness.jpg"); r.convert(Image.FORMAT_L8)
	var ao := Image.load_from_file(dir + "/Rock030_1K-JPG_AmbientOcclusion.jpg"); ao.convert(Image.FORMAT_L8)
	var o := Image.create(c.get_width(), c.get_height(), false, Image.FORMAT_RGB8)
	for y in c.get_height():
		for x in c.get_width():
			o.set_pixel(x, y, Color(ao.get_pixel(x, y).r, r.get_pixel(x, y).r, 0.0))
	print(c.save_jpg(out + "rock_d.jpg", 0.9), n.save_jpg(out + "rock_n.jpg", 0.93), o.save_jpg(out + "rock_orm.jpg", 0.9))
	quit()
