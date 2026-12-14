using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;

namespace Ben10.PhaseZero
{
    public struct PhaseTwoSubmesh
    {
        public int firstIndex;
        public int indexCount;
        public int material;
        public int flags;
    }

    /// <summary>Strict little-endian B10P2MSH v1 reader with SHA-256 and CRC32 verification.</summary>
    public static class PhaseTwoMeshIO
    {
        public const int Version = 1;
        private static readonly byte[] ExpectedMagic = Encoding.ASCII.GetBytes("B10P2MSH");
        private static uint[] crcTable;

        public static Mesh Read(byte[] payload, string expectedSha256, string meshName, out PhaseTwoSubmesh[] submeshes)
        {
            if (payload == null || payload.Length < 28 || payload.Length > 64 * 1024 * 1024)
                throw new InvalidDataException("Invalid B10P2MSH payload size.");
            string actualHash = Sha256Hex(payload);
            if (!string.IsNullOrEmpty(expectedSha256) &&
                !string.Equals(actualHash, expectedSha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"SHA-256 mismatch for {meshName}.");

            using var stream = new MemoryStream(payload, false);
            using var reader = new BinaryReader(stream);
            byte[] magic = reader.ReadBytes(8);
            for (int i = 0; i < ExpectedMagic.Length; i++)
                if (magic[i] != ExpectedMagic[i]) throw new InvalidDataException("B10P2MSH magic mismatch.");
            int version = reader.ReadInt32();
            int vertexCount = reader.ReadInt32();
            int indexCount = reader.ReadInt32();
            int submeshCount = reader.ReadInt32();
            if (version != Version || vertexCount <= 0 || vertexCount > 500000 ||
                indexCount <= 0 || indexCount > 3000000 || indexCount % 3 != 0 ||
                submeshCount <= 0 || submeshCount > 12)
                throw new InvalidDataException("B10P2MSH version/count safety check failed.");
            long expectedLength = 24L + vertexCount * 32L + submeshCount * 16L + indexCount * 4L + 4L;
            if (expectedLength != payload.Length)
                throw new InvalidDataException("B10P2MSH byte length mismatch.");
            int crcOffset = payload.Length - 4;
            uint expectedCrc = (uint)(payload[crcOffset] | (payload[crcOffset + 1] << 8) |
                                      (payload[crcOffset + 2] << 16) | (payload[crcOffset + 3] << 24));
            if (Crc32(payload, payload.Length - 4) != expectedCrc)
                throw new InvalidDataException("B10P2MSH CRC32 mismatch.");

            var vertices = new Vector3[vertexCount];
            var normals = new Vector3[vertexCount];
            var uvs = new Vector2[vertexCount];
            for (int i = 0; i < vertexCount; i++)
                vertices[i] = FiniteVector(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
            for (int i = 0; i < vertexCount; i++)
                normals[i] = FiniteVector(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
            for (int i = 0; i < vertexCount; i++)
            {
                float u = reader.ReadSingle(), v = reader.ReadSingle();
                if (!IsFinite(u) || !IsFinite(v)) throw new InvalidDataException("Non-finite UV.");
                uvs[i] = new Vector2(u, v);
            }
            submeshes = new PhaseTwoSubmesh[submeshCount];
            int cursor = 0;
            for (int i = 0; i < submeshCount; i++)
            {
                PhaseTwoSubmesh submesh = new PhaseTwoSubmesh
                {
                    firstIndex = reader.ReadInt32(),
                    indexCount = reader.ReadInt32(),
                    material = reader.ReadInt32(),
                    flags = reader.ReadInt32(),
                };
                if (submesh.firstIndex != cursor || submesh.indexCount <= 0 || submesh.indexCount % 3 != 0 ||
                    submesh.firstIndex + submesh.indexCount > indexCount || submesh.material < 0 || submesh.material > 8)
                    throw new InvalidDataException("Malformed B10P2MSH submesh.");
                cursor += submesh.indexCount;
                submeshes[i] = submesh;
            }
            if (cursor != indexCount) throw new InvalidDataException("Incomplete B10P2MSH submesh coverage.");
            int[] allIndices = new int[indexCount];
            for (int i = 0; i < indexCount; i++)
            {
                uint index = reader.ReadUInt32();
                if (index >= (uint)vertexCount) throw new InvalidDataException("B10P2MSH index outside vertex buffer.");
                allIndices[i] = (int)index;
            }

            var mesh = new Mesh { name = meshName, indexFormat = IndexFormat.UInt32 };
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.uv = uvs;
            mesh.subMeshCount = submeshCount;
            for (int i = 0; i < submeshCount; i++)
            {
                PhaseTwoSubmesh submesh = submeshes[i];
                var indices = new int[submesh.indexCount];
                Array.Copy(allIndices, submesh.firstIndex, indices, 0, submesh.indexCount);
                mesh.SetTriangles(indices, i, false);
            }
            mesh.RecalculateBounds();
            return mesh;
        }

        public static string Sha256Hex(byte[] payload)
        {
            using SHA256 sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(payload)).Replace("-", string.Empty).ToLowerInvariant();
        }

        public static uint Crc32(byte[] payload, int count)
        {
            if (crcTable == null)
            {
                crcTable = new uint[256];
                for (uint i = 0; i < 256; i++)
                {
                    uint value = i;
                    for (int bit = 0; bit < 8; bit++) value = (value & 1) != 0 ? 0xEDB88320u ^ (value >> 1) : value >> 1;
                    crcTable[i] = value;
                }
            }
            uint crc = 0xFFFFFFFFu;
            for (int i = 0; i < count; i++) crc = crcTable[(crc ^ payload[i]) & 0xFF] ^ (crc >> 8);
            return crc ^ 0xFFFFFFFFu;
        }

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        private static Vector3 FiniteVector(float x, float y, float z)
        {
            if (!IsFinite(x) || !IsFinite(y) || !IsFinite(z))
                throw new InvalidDataException("Non-finite vertex/normal.");
            return new Vector3(x, y, z);
        }
    }
}
