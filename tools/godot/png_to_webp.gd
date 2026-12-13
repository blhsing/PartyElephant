extends SceneTree
# Converts the baked surf_*.png arrays to lossy WebP sources (the import is VRAM compressed anyway).
func _init() -> void:
	var dir := "res://assets/minigames/rally/textures/"
	for n in ["albedo", "normal", "orm"]:
		var img := Image.load_from_file(dir + "surf_" + n + ".png")
		var q := 0.95 if n == "normal" else 0.9
		print(n, " ", img.save_webp(dir + "surf_" + n + ".webp", true, q))
	quit()
