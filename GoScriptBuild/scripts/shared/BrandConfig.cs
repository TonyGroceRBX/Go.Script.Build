// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace GoScriptBuild.Shared;

/// <summary>
/// Central brand + domain configuration. Change the domain in ONE place here
/// (and mirror it in website/config.js for the web shell). Defaults to local
/// endpoints so the game runs locally; swap <see cref="Domain"/> for a real
/// domain when deploying.
/// </summary>
public static class BrandConfig
{
	// ---- EDIT THIS ONE LINE to point at a real domain later ----
	// Examples: "localhost:8080" (local stub), "goscriptbuild.com" (prod)
	public const string Domain = "goscriptbuild.com";

	// Scheme for the main site. Use "http" locally, "https" in production.
	public const string Scheme = "https";

	public const string ProductDisplayName = "Go.Script.Build()";
	public const string ProductNamespace = "GoScriptBuild";
	public const string BundleIdPrefix = "com.goscriptbuild";
	public const string DeeplinkScheme = "goscriptbuild";
	public const string UserDirName = "GoScriptBuildClient";

	// Local development and end-to-end tests can point the apps at another copy of the website
	// with GSB_SITE_ORIGIN (an https origin, or http on a loopback address only). Releases never
	// set it, so players always talk to the live site.
	private static readonly string? OriginOverride = ReadOriginOverride(System.Environment.GetEnvironmentVariable("GSB_SITE_ORIGIN"));

	public static string? ReadOriginOverride(string? value)
	{
		if (string.IsNullOrWhiteSpace(value) || !System.Uri.TryCreate(value.Trim(), System.UriKind.Absolute, out var uri)) return null;
		if (uri.UserInfo.Length != 0 || (uri.PathAndQuery != "/" && uri.PathAndQuery.Length != 0) || uri.Fragment.Length != 0) return null;
		if (uri.Scheme != "https" && !(uri.Scheme == "http" && uri.IsLoopback)) return null;
		return uri.GetLeftPart(System.UriPartial.Authority) + "/";
	}

	public static string MainEndpoint => OriginOverride ?? $"{Scheme}://{Domain}/";
	// The site serves the engine's /v1/... compatibility routes from the same origin (no separate api. subdomain).
	public static string ApiEndpoint => OriginOverride ?? $"{Scheme}://{Domain}/";
	// Branding images (logo, icon, boot splash) come from the website only.
	public static string BrandImageEndpoint => $"{MainEndpoint}brand";
	// The creator pulls documentation from the live website, not a local file path.
	public static string DocsEndpoint => $"{ApiEndpoint}docs";
	public static string LuauDocsEndpoint => $"{ApiEndpoint}luau-docs";
}