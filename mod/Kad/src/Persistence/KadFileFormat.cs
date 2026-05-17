using System;
using System.IO;
using ProtoBuf;
using Kad.Persistence.Protos;

namespace Kad.Persistence;

/// <summary>
/// KAD binary file format prefix: 8 bytes.
/// Bytes 0-2: 'K' 'A' 'D'
/// Byte 3:    'W' (workspace)
/// Bytes 4-7: version (uint32 little-endian)
///
/// The payload after the header is a single protobuf-encoded KadFile.
/// </summary>
public static class KadFileFormat {
  public const uint CurrentVersion = 1;
  public const char TypeWorkspace = 'W';

  public static void WritePrefix(Stream stream, char type) {
    stream.WriteByte((byte)'K');
    stream.WriteByte((byte)'A');
    stream.WriteByte((byte)'D');
    stream.WriteByte((byte)type);
    var versionBytes = BitConverter.GetBytes(CurrentVersion);
    stream.Write(versionBytes, 0, 4);
  }

  public static (char type, uint version) ReadPrefix(Stream stream) {
    var header = new byte[8];
    int read = stream.Read(header, 0, 8);
    if (read < 8)
      throw new InvalidDataException("File too short for KAD header");
    if (header[0] != 'K' || header[1] != 'A' || header[2] != 'D')
      throw new InvalidDataException($"Invalid KAD magic: {(char)header[0]}{(char)header[1]}{(char)header[2]}");

    char type = (char)header[3];
    if (type != TypeWorkspace)
      throw new InvalidDataException($"Unknown KAD file type: '{type}'");

    uint version = BitConverter.ToUInt32(header, 4);
    return (type, version);
  }

  public static void WriteWorkspace(Stream stream, KadFile file) {
    WritePrefix(stream, TypeWorkspace);
    Serializer.Serialize(stream, file);
  }

  public static KadFile ReadWorkspace(Stream stream) {
    var (type, version) = ReadPrefix(stream);
    if (type != TypeWorkspace)
      throw new InvalidDataException($"Expected workspace file ('W'), got '{type}'");
    if (version != CurrentVersion)
      throw new InvalidDataException($"Unsupported KAD file version: {version} (this build expects {CurrentVersion})");
    return Serializer.Deserialize<KadFile>(stream);
  }
}
