// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using GoScriptBuild.Attributes;

namespace GoScriptBuild.Scripting.Datatypes;

public class GSBColor : IScriptGDObject
{
	internal Color color;

	[ScriptProperty] public float R { get => color.R; set => color.R = value; }
	[ScriptProperty] public float G { get => color.G; set => color.G = value; }
	[ScriptProperty] public float B { get => color.B; set => color.B = value; }
	[ScriptProperty] public float A { get => color.A; set => color.A = value; }

	/// <summary>
	/// Shorthand for Color.New(0, 0, 0, 0).
	/// </summary>
	[ScriptProperty] public static GSBColor Transparent => new() { R = 0f, G = 0f, B = 0f, A = 0f };
	/// <summary>
	/// Shorthand for Color.New().
	/// </summary>
	[ScriptProperty] public static GSBColor Black => new() { R = 0f, G = 0f, B = 0f, A = 1f };
	/// <summary>
	/// Shorthand for Color.New(0.5).
	/// </summary>
	[ScriptProperty] public static GSBColor Gray => new() { R = 0.5f, G = 0.5f, B = 0.5f, A = 1f };
	/// <summary>
	/// Shorthand for Color.New(1).
	/// </summary>
	[ScriptProperty] public static GSBColor White => new() { R = 1f, G = 1f, B = 1f, A = 1f };
	/// <summary>
	/// Shorthand for Color.New(1, 0, 0).
	/// </summary>
	[ScriptProperty] public static GSBColor Red => new() { R = 1f, G = 0f, B = 0f, A = 1f };
	/// <summary>
	/// Shorthand for Color.New(1, 1, 0).
	/// </summary>
	[ScriptProperty] public static GSBColor Yellow => new() { R = 1f, G = 1f, B = 0f, A = 1f };
	/// <summary>
	/// Shorthand for Color.New(0, 1, 0).
	/// </summary>
	[ScriptProperty] public static GSBColor Green => new() { R = 0f, G = 1f, B = 0f, A = 1f };
	/// <summary>
	/// Shorthand for Color.New(0, 1, 1).
	/// </summary>
	[ScriptProperty] public static GSBColor Cyan => new() { R = 0f, G = 1f, B = 1f, A = 1f };
	/// <summary>
	/// Shorthand for Color.New(0, 0, 1).
	/// </summary>
	[ScriptProperty] public static GSBColor Blue => new() { R = 0f, G = 0f, B = 1f, A = 1f };
	/// <summary>
	/// Shorthand for Color.New(1, 0, 1).
	/// </summary>
	[ScriptProperty] public static GSBColor Magenta => new() { R = 1f, G = 0f, B = 1f, A = 1f };

	public static GSBColor FromGDClass(Color clr)
	{
		return new GSBColor()
		{
			color = clr
		};
	}

	public object ToGDClass()
	{
		return color;
	}

	[ScriptMethod]
	public static GSBColor New()
	{
		return new()
		{
			R = 0,
			G = 0,
			B = 0,
			A = 1
		};
	}

	[ScriptMethod]
	public static GSBColor New(float d)
	{
		return new()
		{
			R = d,
			G = d,
			B = d,
			A = 1
		};
	}

	[ScriptMethod]
	public static GSBColor New(float r, float g, float b)
	{
		return new()
		{
			R = r,
			G = g,
			B = b,
			A = 1
		};
	}

	[ScriptMethod]
	public static GSBColor New(float r, float g, float b, float a)
	{
		return new()
		{
			R = r,
			G = g,
			B = b,
			A = a
		};
	}

	[ScriptMetamethod(ScriptObjectMetamethod.Add)]
	public static GSBColor Add(GSBColor a, GSBColor b)
	{
		return FromGDClass(a.color + b.color);
	}

	[ScriptMetamethod(ScriptObjectMetamethod.Sub)]
	public static GSBColor Sub(GSBColor a, GSBColor b)
	{
		return FromGDClass(a.color - b.color);
	}

	[ScriptMetamethod(ScriptObjectMetamethod.Mul)]
	public static object Mul(GSBColor a, object b)
	{
		if (b is double d)
			return FromGDClass(a.color * new Color((float)d, (float)d, (float)d));
		return FromGDClass(a.color);
	}

	[ScriptMetamethod(ScriptObjectMetamethod.Eq)]
	public static bool Eq(GSBColor a, GSBColor b)
	{
		return a.color == b.color;
	}

	[ScriptMetamethod(ScriptObjectMetamethod.ToString)]
	public static string ToString(GSBColor? v)
	{
		if (v == null) return "<Color>";
		return $"<Color:({v.color.R}, {v.color.G}, {v.color.B}, {v.color.A})>";
	}

	[ScriptMethod]
	public static GSBColor Random()
	{
		return New(GD.Randf(), GD.Randf(), GD.Randf());
	}

	[ScriptMethod]
	public static GSBColor FromRGB(float r, float g, float b, float a = 1)
	{
		return FromGDClass(new Color(r / 255, g / 255, b / 255, a));
	}

	[ScriptMethod]
	public static GSBColor FromHex(string hex)
	{
		return FromGDClass(Color.FromString(hex, new(1, 1, 1)));
	}

	[ScriptMethod(ConvertParamsToGD = false, SemiStatic = true)]
	public static string ToHex(GSBColor c)
	{
		return c.color.ToHtml();
	}

	[ScriptMethod]
	public static GSBColor FromHSV(float h, float s, float v, float a = 1)
	{
		return FromGDClass(Color.FromHsv(h, s, v, a));
	}

	[ScriptMethod(ConvertParamsToGD = false, SemiStatic = true)]
	public static GSBColor Lerp(GSBColor a, GSBColor b, float t)
	{
		return FromGDClass(a.color.Lerp(b.color, t));
	}
}
