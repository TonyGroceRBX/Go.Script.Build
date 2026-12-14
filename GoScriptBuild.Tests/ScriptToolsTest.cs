// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

// Creator sources are excluded from a normal build, so these tests need:
//   dotnet test --project GoScriptBuild.Tests/GoScriptBuild.Tests.csproj -p:PT_BUILD_TARGET=CREATOR
#if CREATOR
using GoScriptBuild.Creator.Docs;
using GoScriptBuild.Creator.LSP;
using GoScriptBuild.Shared;
using System;
using System.IO;

namespace GoScriptBuild.Tests;

/// <summary>
/// Covers the editor template index and the website docs cache without a GUI.
/// </summary>
public class ScriptToolsTest
{
	private static string TempFolder()
	{
		string folder = Path.Combine(Path.GetTempPath(), "gsb-test-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(folder);
		return folder;
	}

	[Theory]
	[InlineData("func")]
	[InlineData("fu")]
	[InlineData("FUNC")]
	public void LuaTemplatesMatchAPrefix(string typed)
	{
		LuaTemplateIndex.LoadUserTemplates(TempFolder());

		var items = LuaTemplateIndex.For(typed, false);

		Assert.Contains(items, item => item.DisplayText == "func" && item.InsertText.Contains("local function"));
	}

	[Fact]
	public void JsonTemplatesDoNotLeakIntoLuau()
	{
		LuaTemplateIndex.LoadUserTemplates(TempFolder());

		Assert.DoesNotContain(LuaTemplateIndex.For("", false), item => item.DisplayText == "settings");
		Assert.Contains(LuaTemplateIndex.For("settings", true), item => item.DisplayText == "settings" && item.InsertText.Contains("roundSeconds"));
	}

	[Fact]
	public void ProjectTemplatesComeFromDotGsb()
	{
		string folder = TempFolder();
		string luau = Path.Combine(folder, ".gsb", "luau");
		Directory.CreateDirectory(luau);
		File.WriteAllText(Path.Combine(luau, "templates.json"),
			"""[{"key":"wave","detail":"My wave spawner","body":"for i = 1, 3 do\\n    wait(5)\\nend","json":false}]""");

		LuaTemplateIndex.LoadUserTemplates(folder);

		var items = LuaTemplateIndex.For("wave", false);
		Assert.Contains(items, item => item.DisplayText == "wave" && item.Detail == "My wave spawner");
	}

	[Fact]
	public void DocsCacheLoadsAndSearches()
	{
		string folder = TempFolder();
		string cache = SiteDocsService.CacheFolderFor(folder);
		Directory.CreateDirectory(cache);
		File.WriteAllText(Path.Combine(cache, "index.json"),
			"""[{"slug":"coroutine","title":"coroutine Library","cat":"Languages & Libraries","summary":"Coroutines let a function pause.","siteUrl":"https://luau.org/library","text":"coroutine.wrap coroutine.resume"},{"slug":"math","title":"math Library","cat":"Languages & Libraries","summary":"Numbers.","siteUrl":"https://luau.org/library","text":"math.abs math.clamp"}]""");

		int count = SiteDocsService.LoadCache(folder);
		Assert.Equal(2, count);

		var found = SiteDocsService.Search("coroutine");
		Assert.Single(found);
		Assert.Equal("coroutine", found[0].Slug);
		Assert.Equal("Languages & Libraries", found[0].Category);
		Assert.Empty(SiteDocsService.Search("no-such-topic"));
	}

	[Fact]
	public void MissingDocsCacheIsEmptyNotAnError()
	{
		int count = SiteDocsService.LoadCache(TempFolder());
		Assert.Equal(0, count);
		Assert.Empty(SiteDocsService.Search("math"));
	}

	[Fact]
	public void DocsEndpointPointsAtTheWebsite()
	{
		Assert.StartsWith("http", BrandConfig.DocsEndpoint);
		Assert.EndsWith("/docs", BrandConfig.DocsEndpoint);
		Assert.EndsWith("/luau-docs", BrandConfig.LuauDocsEndpoint);
		Assert.DoesNotContain("file:///", BrandConfig.DocsEndpoint);
	}
}
#endif
