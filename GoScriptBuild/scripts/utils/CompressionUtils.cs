// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System;
using ZstdSharp;

namespace GoScriptBuild.Utils.Compression;

public static class ZstdCompressionUtils
{
	public static byte[] Compress(byte[] data)
	{
		if (data == null || data.Length == 0) return [];

		using Compressor compressor = new();
		Span<byte> compressed = compressor.Wrap(data);
		return compressed.ToArray();
	}

	/// <summary>The most a message from the other side may unpack to. The world comes in parts far smaller than this.</summary>
	public const int LargestMessage = 256 * 1024 * 1024;

	/// <summary>Unpacks data that came over the network: a tiny message made to fill the memory throws instead.</summary>
	public static byte[] DecompressMessage(byte[] compressedData) => Decompress(compressedData, LargestMessage);

	public static byte[] Decompress(byte[] compressedData, int largest = int.MaxValue)
	{
		if (compressedData == null || compressedData.Length == 0) return [];

		using Decompressor decompressor = new();
		Span<byte> decompressed = decompressor.Unwrap(compressedData, largest);
		return decompressed.ToArray();
	}

	/// <summary>
	/// Checks if data appears to be Zstd-compressed (vs plain JSON).
	/// Zstd frames start with magic bytes 0x28 0xB5 0x2F 0xFD (or skippable frames 0x50 0x2A 0x4D 0x18).
	/// Plain JSON starts with '{' (0x7B) or '[' (0x5B).
	/// </summary>
	public static bool IsZstdCompressed(byte[] data)
	{
		if (data == null || data.Length < 4) return false;
		// Zstd frame magic: 0x28B52FFD (little-endian)
		if (data[0] == 0x28 && data[1] == 0xB5 && data[2] == 0x2F && data[3] == 0xFD) return true;
		// Skippable frame magic: 0x502A4D18
		if (data[0] == 0x50 && data[1] == 0x2A && data[2] == 0x4D && data[3] == 0x18) return true;
		return false;
	}
}
