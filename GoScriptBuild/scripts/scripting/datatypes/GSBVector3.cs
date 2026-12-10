// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using GoScriptBuild.Attributes;
using GoScriptBuild.Utils;
using System;

namespace GoScriptBuild.Scripting.Datatypes;

public class GSBVector3 : IScriptGDObject
{
	internal Vector3 vector;

	[ScriptProperty] public float X { get => vector.X; set => vector.X = value; }
	[ScriptProperty] public float Y { get => vector.Y; set => vector.Y = value; }
	[ScriptProperty] public float Z { get => vector.Z; set => vector.Z = value; }

	[ScriptProperty] public static GSBVector3 Forward { get; private set; } = new() { X = 0, Y = 0, Z = -1 };
	[ScriptProperty] public static GSBVector3 Back { get; private set; } = new() { X = 0, Y = 0, Z = 1 };
	[ScriptProperty] public static GSBVector3 Down { get; private set; } = new() { X = 0, Y = -1, Z = 0 };
	[ScriptProperty] public static GSBVector3 Left { get; private set; } = new() { X = -1, Y = 0, Z = 0 };
	[ScriptProperty] public static GSBVector3 One { get; private set; } = new() { X = 1, Y = 1, Z = 1 };
	[ScriptProperty] public static GSBVector3 Zero { get; private set; } = new() { X = 0, Y = 0, Z = 0 };
	[ScriptProperty] public static GSBVector3 Right { get; private set; } = new() { X = 1, Y = 0, Z = 0 };
	[ScriptProperty] public static GSBVector3 Up { get; private set; } = new() { X = 0, Y = 1, Z = 0 };

	[ScriptProperty] public float Magnitude => vector.Length();
	[ScriptProperty] public GSBVector3 Normalized => FromGDClass(vector.Normalized());
	[ScriptProperty] public float SqrMagnitude => vector.LengthSquared();

	public static GSBVector3 FromGDClass(Vector3 vec)
	{
		return new GSBVector3()
		{
			vector = vec
		};
	}

	public object ToGDClass()
	{
		return vector;
	}

	[ScriptMethod(ConvertParamsToGD = false)]
	public static GSBVector3 New()
	{
		return new()
		{
			X = 0,
			Y = 0,
			Z = 0
		};
	}

	[ScriptMethod(ConvertParamsToGD = false)]
	public static GSBVector3 New(float d)
	{
		return new()
		{
			X = d,
			Y = d,
			Z = d
		};
	}

	[ScriptMethod(ConvertParamsToGD = false)]
	public static GSBVector3 New(float x, float y)
	{
		return new()
		{
			X = x,
			Y = y,
			Z = 0
		};
	}

	[ScriptMethod(ConvertParamsToGD = false)]
	public static GSBVector3 New(float x, float y, float z)
	{
		//GSB.Print("New vector3: ", x, y, z);
		return new()
		{
			X = x,
			Y = y,
			Z = z
		};
	}

	[ScriptMethod(ConvertParamsToGD = false)]
	public static GSBVector3 New(GSBVector2 v)
	{
		return new()
		{
			X = v.X,
			Y = v.Y,
			Z = 0
		};
	}

	[ScriptMetamethod(ScriptObjectMetamethod.Add)]
	public static GSBVector3 Add(GSBVector3 a, GSBVector3 b)
	{
		return FromGDClass(a.vector + b.vector);
	}

	[ScriptMetamethod(ScriptObjectMetamethod.Sub)]
	public static GSBVector3 SubVectorVector(GSBVector3 a, GSBVector3 b)
	=> FromGDClass(a.vector - b.vector);

	[ScriptMetamethod(ScriptObjectMetamethod.Sub)]
	public static GSBVector3 SubVectorQuaternion(GSBVector3 a, GSBQuaternion q)
		=> FromGDClass(a.vector - new Vector3(q.X, q.Y, q.Z));

	[ScriptMetamethod(ScriptObjectMetamethod.Mul)]
	public static GSBVector3 MulVectorVector(GSBVector3 a, GSBVector3 b)
	=> FromGDClass(a.vector * b.vector);

	[ScriptMetamethod(ScriptObjectMetamethod.Mul)]
	public static GSBVector3 MulVectorScalar(GSBVector3 a, double scalar)
		=> FromGDClass(a.vector * (float)scalar);

	[ScriptMetamethod(ScriptObjectMetamethod.Mul)]
	public static GSBVector3 MulScalarVector(double scalar, GSBVector3 b)
		=> FromGDClass(b.vector * (float)scalar);

	[ScriptMetamethod(ScriptObjectMetamethod.Mul)]
	public static GSBVector3 MulVectorQuaternion(GSBVector3 a, GSBQuaternion q)
		=> FromGDClass(a.vector * q.quat.Normalized());

	[ScriptMetamethod(ScriptObjectMetamethod.Div)]
	public static GSBVector3 Div(GSBVector3 a, double b)
	{
		return FromGDClass(a.vector / (float)b);
	}

	[ScriptMetamethod(ScriptObjectMetamethod.Mod)]
	public static GSBVector3 Mod(GSBVector3 a, GSBVector3 b)
	{
		return FromGDClass(new Vector3(
			a.vector.X % b.vector.X,
			a.vector.Y % b.vector.Y,
			a.vector.Z % b.vector.Z
		));
	}

	[ScriptMetamethod(ScriptObjectMetamethod.Unm)]
	public static GSBVector3 Unm(GSBVector3 a)
	{
		return FromGDClass(-a.vector);
	}

	[ScriptMetamethod(ScriptObjectMetamethod.Pow)]
	public static GSBVector3 Pow(GSBVector3 a, GSBVector3 b)
	{
		return FromGDClass(new Vector3(
			(float)Math.Pow(a.vector.X, b.vector.X),
			(float)Math.Pow(a.vector.Y, b.vector.Y),
			(float)Math.Pow(a.vector.Z, b.vector.Z)
		));
	}

	[ScriptMetamethod(ScriptObjectMetamethod.Eq)]
	public static bool Eq(GSBVector3 a, GSBVector3 b)
	{
		return a.vector == b.vector;
	}

	[ScriptMetamethod(ScriptObjectMetamethod.Lt)]
	public static bool Lt(GSBVector3 a, GSBVector3 b)
	{
		return a.vector.LengthSquared() < b.vector.LengthSquared();
	}

	[ScriptMetamethod(ScriptObjectMetamethod.Le)]
	public static bool Le(GSBVector3 a, GSBVector3 b)
	{
		return a.vector.LengthSquared() <= b.vector.LengthSquared();
	}

	[ScriptMetamethod(ScriptObjectMetamethod.Len)]
	public static double Len(GSBVector3 a)
	{
		return a.vector.Length();
	}

	[ScriptMetamethod(ScriptObjectMetamethod.ToString)]
	public static string ToString(GSBVector3? v)
	{
		if (v == null) return "<Vector3>";
		return $"<Vector3:({v.vector.X}, {v.vector.Y}, {v.vector.Z})>";
	}

	[ScriptMethod(ConvertParamsToGD = false, SemiStatic = true)] public static float Angle(GSBVector3 from, GSBVector3 to) => from.vector.AngleTo(to.vector);
	//[ScriptMethod] public static Vector3 ClampMagnitude(Vector3 vector, float maxLength) => vector.Clamp(vector, maxLength);
	[ScriptMethod(ConvertParamsToGD = false, SemiStatic = true)] public static GSBVector3 Cross(GSBVector3 lhs, GSBVector3 rhs) => FromGDClass(lhs.vector.Cross(rhs.vector));
	[ScriptMethod(ConvertParamsToGD = false, SemiStatic = true)] public static float Distance(GSBVector3 a, GSBVector3 b) => a.vector.DistanceTo(b.vector);
	[ScriptMethod(ConvertParamsToGD = false, SemiStatic = true)] public static float SqrDistance(GSBVector3 a, GSBVector3 b) => a.vector.DistanceSquaredTo(b.vector);
	[ScriptMethod(ConvertParamsToGD = false, SemiStatic = true)] public static float Dot(GSBVector3 lhs, GSBVector3 rhs) => lhs.vector.Dot(rhs.vector);
	[ScriptMethod(ConvertParamsToGD = false, SemiStatic = true)] public static GSBVector3 Lerp(GSBVector3 a, GSBVector3 b, float t) => FromGDClass(a.vector.Lerp(b.vector, t));
	[ScriptMethod(ConvertParamsToGD = false, SemiStatic = true)] public static GSBVector3 Max(GSBVector3 lhs, GSBVector3 rhs) => FromGDClass(lhs.vector.Max(rhs.vector));
	[ScriptMethod(ConvertParamsToGD = false, SemiStatic = true)] public static GSBVector3 Min(GSBVector3 lhs, GSBVector3 rhs) => FromGDClass(lhs.vector.Min(rhs.vector));
	[ScriptMethod(ConvertParamsToGD = false, SemiStatic = true)] public static GSBVector3 MoveTowards(GSBVector3 current, GSBVector3 target, float maxDistanceDelta) => FromGDClass(current.vector.MoveToward(target.vector, maxDistanceDelta));
	[ScriptMethod(ConvertParamsToGD = false, SemiStatic = true)] public static GSBVector3 Normalize(GSBVector3 value) => FromGDClass(value.vector.Normalized());
	[ScriptMethod(ConvertParamsToGD = false, SemiStatic = true)] public static GSBVector3 Project(GSBVector3 vector, GSBVector3 onNormal) => FromGDClass(vector.vector.Project(onNormal.vector));
	[ScriptMethod(ConvertParamsToGD = false, SemiStatic = true)] public static GSBVector3 ProjectOnPlane(GSBVector3 vector, GSBVector3 planeNormal) => FromGDClass(vector.vector.Slide(planeNormal.vector.Normalized()));
	[ScriptMethod(ConvertParamsToGD = false, SemiStatic = true)] public static GSBVector3 Reflect(GSBVector3 inDirection, GSBVector3 inNormal) => FromGDClass(inDirection.vector.Reflect(inNormal.vector));
	//[ScriptMethod] public static Vector3 RotateTowards(Vector3 current, Vector3 target, float maxRadiansDelta, float maxMagnitudeDelta) => current.RotateTowards(current, target, maxRadiansDelta, maxMagnitudeDelta);
	//public static Vector3 Scale(Vector3 a, Vector3 b) => a.Scale(b);
	[ScriptMethod(ConvertParamsToGD = false, SemiStatic = true)] public static float SignedAngle(GSBVector3 from, GSBVector3 to, GSBVector3 axis) => from.vector.SignedAngleTo(to.vector, axis.vector);

	[ScriptMethod(ConvertParamsToGD = false, SemiStatic = true)]
	public static GSBVector3 Slerp(GSBVector3 a, GSBVector3 b, float t)
	{
		Vector3 normalizedA = a.vector.Normalized();
		Vector3 normalizedB = b.vector.Normalized();
		return FromGDClass(normalizedA.Slerp(normalizedB, t));
	}
	//public static Vector3 SlerpUnclamped(Vector3 a, Vector3 b, float t) => a.SlerpUnclamped(b, t);
	//public static Vector3 SmoothDamp(Vector3 current, Vector3 target, ref Vector3 currentVelocity, float smoothTime, float maxSpeed, float deltaTime) => current.SmoothDamp(target, ref currentVelocity, smoothTime, maxSpeed, deltaTime);
	[ScriptMethod(ConvertParamsToGD = false, SemiStatic = true)] public static GSBVector3 Floor(GSBVector3 val) => FromGDClass(val.vector.Floor());
	[ScriptMethod(ConvertParamsToGD = false, SemiStatic = true)] public static GSBVector3 Ceil(GSBVector3 val) => FromGDClass(val.vector.Ceil());
	[ScriptMethod(ConvertParamsToGD = false, SemiStatic = true)] public static GSBVector3 Round(GSBVector3 val) => FromGDClass(val.vector.Round());
	[ScriptMethod(ConvertParamsToGD = false, SemiStatic = true)] public static GSBVector3 Abs(GSBVector3 val) => FromGDClass(val.vector.Abs());
	[ScriptMethod(ConvertParamsToGD = false, SemiStatic = true)] public static GSBVector3 Sign(GSBVector3 val) => FromGDClass(val.vector.Sign());
	[ScriptMethod(ConvertParamsToGD = false, SemiStatic = true)] public static GSBVector3 Rotated(GSBVector3 val, GSBVector3 axis, float angle) => FromGDClass(val.vector.Rotated(axis.vector, angle));
	[ScriptMethod(ConvertParamsToGD = false, SemiStatic = true)] public static GSBVector3 LimitLength(GSBVector3 val, float length) => FromGDClass(val.vector.LimitLength(length));
	[ScriptMethod(ConvertParamsToGD = false, SemiStatic = true)] public static GSBVector3 Clamp(GSBVector3 val, GSBVector3 min, GSBVector3 max) => FromGDClass(val.vector.Clamp(min.vector, max.vector));
	[ScriptMethod(ConvertParamsToGD = false, SemiStatic = true)] public static GSBVector3 RadToDeg(GSBVector3 val) => FromGDClass(val.vector.RadToDeg());
	[ScriptMethod(ConvertParamsToGD = false, SemiStatic = true)] public static GSBVector3 DegToRad(GSBVector3 val) => FromGDClass(val.vector.DegToRad());
}
