@tool
extends EditorExportPlugin
class_name GoScriptBuildMobileExportPlugin

var original_settings := {}

func _get_name() -> String:
	return "MobileExportPlugin"

func _export_begin(features: PackedStringArray, is_debug: bool, path: String, flags: int) -> void:
	if "android" in features or "ios" in features:
		print("Exporting for mobile, applying settings...")

		# Save original settings before changing
		_store_original("application/boot_splash/bg_color")
		_store_original("application/boot_splash/show_image")

		# Apply mobile overrides
		ProjectSettings.set_setting("application/boot_splash/bg_color", "#213e61")
		ProjectSettings.set_setting("application/boot_splash/show_image", false)
		if "android" in features:
			_store_original("application/config/version")
			ProjectSettings.set_setting("application/config/version", _android_version())

		ProjectSettings.save()

func _supports_platform(platform) -> bool:
	if platform is EditorExportPlatformAndroid:
		return true
	return false


# GSB: the website screen of the Android app, built by tools/android/build_site_view.sh.
func _get_android_libraries(_platform: EditorExportPlatform, _debug: bool) -> PackedStringArray:
	if FileAccess.file_exists("res://addons/GsbSiteView/bin/GsbSiteView.aar"):
		return PackedStringArray(["GsbSiteView/bin/GsbSiteView.aar"])
	return PackedStringArray()


func _get_export_options_overrides(platform) -> Dictionary:
	if not platform is EditorExportPlatformAndroid:
		return {}
	# Android installs an update only over a lower code: 1.0.5 is 10005, 1.2.13 is 10213.
	var version := _android_version()
	var parts := version.split(".")
	# GSB: with linux-bionic .NET looks for OpenSSL, which phones do not have, and the app closes on its first
	# encrypted connection. The android target uses the phone's own encryption (started by GsbSiteView).
	return {
		"dotnet/android_use_linux_bionic": false,
		"version/name": version,
		"version/code": int(parts[0]) * 10000 + int(parts[1]) * 100 + int(parts[2]),
		"command_line/extra_args": OS.get_environment("GSB_ANDROID_ARGS"),
	}


# The engine's version, or GSB_ANDROID_VERSION for the test versions of tools/android/update_test.sh.
func _android_version() -> String:
	var version := OS.get_environment("GSB_ANDROID_VERSION")
	return version if version != "" else str(ProjectSettings.get_setting("application/config/version"))


func _export_end() -> void:
	if not original_settings.is_empty():
		print("Restoring original settings...")

		for key in original_settings.keys():
			if original_settings[key] == null:
				ProjectSettings.clear(key)
			else:
				ProjectSettings.set_setting(key, original_settings[key])

		ProjectSettings.save()
		original_settings.clear()

func _store_original(key: String) -> void:
	if not original_settings.has(key):
		if ProjectSettings.has_setting(key):
			original_settings[key] = ProjectSettings.get_setting(key)
		else:
			original_settings[key] = null
