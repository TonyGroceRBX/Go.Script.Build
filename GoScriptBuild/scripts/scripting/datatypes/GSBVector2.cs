// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using GoScriptBuild.Attributes;
using System;

namespace GoScriptBuild.Scripting.Datatypes;

public class GSBVector2 : IScriptGDObject
{
	internal Vector2 vector;

	[ScriptProperty] public float X { get => vector.X; set => vector.X = value; }
	[ScriptProperty] public float Y { get => vector.Y; set => vector.Y = value; }


	[ScriptProperty] public static GSBVector2 Down { get; private set; } = new() { X = 0, Y = -1 };
	[ScriptProperty] public static GSBVector2 Left { get; private set; } = new() { X = -1, Y = 0 };
	[ScriptProperty] public static GSBVector2 One { get; private set; } = new() { X = 1, Y = 1 };
	[ScriptProperty] public static GSBVector2 Zero { get; private set; } = new() { X = 0, Y = 0 };
	[ScriptProperty] public static GSBVector2 Right { get; private set; } = new() { X = 1, Y = 0 };
	[ScriptProperty] public static GSBVector2 Up { get; private set; } = new() { X = 0, Y = 1 };

	[ScriptProperty] public float Magnitude => vector.Length();
	[ScriptProperty] public GSBVector2 Normalized => FromGDClass(vector.Normalized());
	[ScriptProperty] public float SqrMagnitude => vector.LengthSquared();

	public static GSBVector2 FromGDClass(Vector2 vec)
	{
		return new GSBVector2()
		{
			vector = (Vector2)vec
		};
	}

	public object ToGDClass()
	{
		return vector;
	}

	[ScriptMethod]
	public static GSBVector2 New()
	{
		return new()
		{
			X = 0,
			Y = 0,
		};
	}

	[ScriptMethod]
	public static GSBVector2 New(float d)
	{
		return new()
		{
			X = d,
			Y = d,
		};
	}

	[ScriptMethod]
	public static GSBVector2 New(float x, float y)
	{
		return new()
		{
			X = x,
			Y = y,
		};
	}

	[ScriptMetamethod(ScriptObjectMetamethod.Add)]
	public static GSBVector2 Add(GSBVector2 a, GSBVector2 b)
	{
		return FromGDClass(a.vector + b.vector);
	}

	[ScriptMetamethod(ScriptObjectMetamethod.Sub)]
	public static GSBVector2 Sub(GSBVector2 a, GSBVector2 b)
	{
		return FromGDClass(a.vector - b.vector);
	}

	[ScriptMetamethod(ScriptObjectMetamethod.Mul)]
	public static GSBVector2 MulVectorVector(GSBVector2 a, GSBVector2 b)
		=> FromGDClass(a.vector * b.vector);

	[ScriptMetamethod(ScriptObjectMetamethod.Mul)]
	public static GSBVector2 MulVectorScalar(GSBVector2 a, double scalar)
		=> FromGDClass(a.vector * (float)scalar);

	[ScriptMetamethod(ScriptObjectMetamethod.Mul)]
	public static GSBVector2 MulScalarVector(double scalar, GSBVector2 b)
		=> FromGDClass(b.vector * (float)scalar);

	[ScriptMetamethod(ScriptObjectMetamethod.Div)]
	public static GSBVector2 Div(GSBVector2 a, double b)
	{
		return FromGDClass(a.vector / (float)b);
	}

	[ScriptMetamethod(ScriptObjectMetamethod.Mod)]
	public static GSBVector2 Mod(GSBVector2 a, GSBVector2 b)
	{
		return FromGDClass(new Vector2(
			a.vector.X % b.vector.X,
			a.vector.Y % b.vector.Y
		));
	}

	[ScriptMetamethod(ScriptObjectMetamethod.Unm)]
	public static GSBVector2 Unm(GSBVector2 a)
	{
		return FromGDClass(-a.vector);
	}

	[ScriptMetamethod(ScriptObjectMetamethod.Pow)]
	public static GSBVector2 Pow(GSBVector2 a, GSBVector2 b)
	{
		return FromGDClass(new Vector2(
			(float)Math.Pow(a.vector.X, b.vector.X),
			(float)Math.Pow(a.vector.Y, b.vector.Y)
		));
	}

	[ScriptMetamethod(ScriptObjectMetamethod.Eq)]
	public static bool Eq(GSBVector2 a, GSBVector2 b)
	{
		return a.vector == b.vector;
	}

	[ScriptMetamethod(ScriptObjectMetamethod.Lt)]
	public static bool Lt(GSBVector2 a, GSBVector2 b)
	{
		return a.vector.LengthSquared() < b.vector.LengthSquared();
	}

	[ScriptMetamethod(ScriptObjectMetamethod.Le)]
	public static bool Le(GSBVector2 a, GSBVector2 b)
	{
		return a.vector.LengthSquared() <= b.vector.LengthSquared();
	}

	[ScriptMetamethod(ScriptObjectMetamethod.Len)]
	public static double Len(GSBVector2 a)
	{
		return a.vector.Length();
	}

	[ScriptMetamethod(ScriptObjectMetamethod.ToString)]
	public static string ToString(GSBVector2? v)
	{
		if (v == null) return "<Vector2>";
		return $"<Vector2:({v.vector.X}, {v.vector.Y})>";
	}

	[ScriptMethod(ConvertParamsToGD = false, SemiStatic = true)] public static float Angle(GSBVector2 from, GSBVector2 to) => from.vector.AngleTo(to.vector);
	[ScriptMethod(ConvertParamsToGD = false, SemiStatic = true)] public static float Cross(GSBVector2 lhs, GSBVector2 rhs) => lhs.vector.Cross(rhs.vector);
	[ScriptMethod(ConvertParamsToGD = false, SemiStatic = true)] public static float Distance(GSBVector2 a, GSBVector2 b) => a.vector.DistanceTo(b.vector);
	[ScriptMethod(ConvertParamsToGD = false, SemiStatic = true)] public static float SqrDistance(GSBVector2 a, GSBVector2 b) => a.vector.DistanceSquaredTo(b.vector);
	[ScriptMethod(ConvertParamsToGD = false, SemiStatic = true)] public static float Dot(GSBVector2 lhs, GSBVector2 rhs) => lhs.vector.Dot(rhs.vector);
	[ScriptMethod(ConvertParamsToGD = false, SemiStatic = true)] public static GSBVector2 Lerp(GSBVector2 a, GSBVector2 b, float t) => FromGDClass(a.vector.Lerp(b.vector, t));
	[ScriptMethod(ConvertParamsToGD = false, SemiStatic = true)] public static GSBVector2 Max(GSBVector2 lhs, GSBVector2 rhs) => FromGDClass(lhs.vector.Max(rhs.vector));
	[ScriptMethod(ConvertParamsToGD = false, SemiStatic = true)] public static GSBVector2 Min(GSBVector2 lhs, GSBVector2 rhs) => FromGDClass(lhs.vector.Min(rhs.vector));
	[ScriptMethod(ConvertParamsToGD = false, SemiStatic = true)] public static GSBVector2 MoveTowards(GSBVector2 current, GSBVector2 target, float maxDistanceDelta) => FromGDClass(current.vector.MoveToward(target.vector, maxDistanceDelta));
	[ScriptMethod(ConvertParamsToGD = false, SemiStatic = true)] public static GSBVector2 Normalize(GSBVector2 value) => FromGDClass(value.vector.Normalized());
	[ScriptMethod(ConvertParamsToGD = false, SemiStatic = true)] public static GSBVector2 Project(GSBVector2 vector, GSBVector2 onNormal) => FromGDClass(vector.vector.Project(onNormal.vector));
	[ScriptMethod(ConvertParamsToGD = false, SemiStatic = true)] public static GSBVector2 Reflect(GSBVector2 inDirection, GSBVector2 inNormal) => FromGDClass(inDirection.vector.Reflect(inNormal.vector));
	[ScriptMethod(ConvertParamsToGD = false, SemiStatic = true)] public static GSBVector2 Slerp(GSBVector2 a, GSBVector2 b, float t) => FromGDClass(a.vector.Slerp(b.vector, t));
	[ScriptMethod(ConvertParamsToGD = false, SemiStatic = true)] public static GSBVector2 Floor(GSBVector2 val) => FromGDClass(val.vector.Floor());
	[ScriptMethod(ConvertParamsToGD = false, SemiStatic = true)] public static GSBVector2 Ceil(GSBVector2 val) => FromGDClass(val.vector.Ceil());
	[ScriptMethod(ConvertParamsToGD = false, SemiStatic = true)] public static GSBVector2 Round(GSBVector2 val) => FromGDClass(val.vector.Round());
	[ScriptMethod(ConvertParamsToGD = false, SemiStatic = true)] public static GSBVector2 Abs(GSBVector2 val) => FromGDClass(val.vector.Abs());
	[ScriptMethod(ConvertParamsToGD = false, SemiStatic = true)] public static GSBVector2 Sign(GSBVector2 val) => FromGDClass(val.vector.Sign());
	[ScriptMethod(ConvertParamsToGD = false, SemiStatic = true)] public static GSBVector2 Clamp(GSBVector2 val, GSBVector2 min, GSBVector2 max) => FromGDClass(val.vector.Clamp(min.vector, max.vector));
	[ScriptMethod(ConvertParamsToGD = false, SemiStatic = true)] public static GSBVector2 ProjectOnPlane(GSBVector2 vector, GSBVector2 planeNormal) => FromGDClass(vector.vector.Slide(planeNormal.vector.Normalized()));
	[ScriptMethod(ConvertParamsToGD = false, SemiStatic = true)] public static GSBVector2 Rotated(GSBVector2 val, float angle) => FromGDClass(val.vector.Rotated(angle));
	[ScriptMethod(ConvertParamsToGD = false, SemiStatic = true)] public static GSBVector2 LimitLength(GSBVector2 val, float length) => FromGDClass(val.vector.LimitLength(length));
	[ScriptMethod(ConvertParamsToGD = false, SemiStatic = true)]
	public static GSBVector2 RadToDeg(GSBVector2 val) => FromGDClass(new()
	{
		X = Mathf.RadToDeg(val.X),
		Y = Mathf.RadToDeg(val.Y),
	});

	[ScriptMethod(ConvertParamsToGD = false, SemiStatic = true)]
	public static GSBVector2 DegToRad(GSBVector2 val) => FromGDClass(new()
	{
		X = Mathf.DegToRad(val.X),
		Y = Mathf.DegToRad(val.Y),
	});
}
