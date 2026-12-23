using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace Downhill.EditorTools.Checks
{
    /// <summary>
    /// Reads the binary .fbx files that Tools/blender writes, without Unity, to compare what is in the file with what
    /// Unity made of it. Only what those files use: parts that are moved but not turned or scaled, and their meshes.
    /// Positions come out the way Unity has them, so x is the other way round from the file. Plain C#, so it is tested.
    /// </summary>
    public sealed class FbxFile
    {
        public sealed class Part
        {
            public string name;
            public Part parent;
            /// <summary>In the model's own space, metres.</summary>
            public double x, y, z;
            /// <summary>The model kit's "joint" property, or null.</summary>
            public string joint;
            /// <summary>x, y, z of each corner in the model's own space. Empty if the part has no mesh.</summary>
            public double[] vertices = new double[0];
            /// <summary>Three places in vertices for each triangle.</summary>
            public int[] triangles = new int[0];
            internal double moveX, moveY, moveZ;
        }

        public readonly List<Part> parts = new List<Part>();
        public readonly List<string> materials = new List<string>();

        public Part Find(string name) => parts.Find(p => p.name == name);

        /// <summary>The box round every mesh. False if there are none.</summary>
        public bool Bounds(out double[] low, out double[] high)
        {
            low = new[] { double.MaxValue, double.MaxValue, double.MaxValue };
            high = new[] { double.MinValue, double.MinValue, double.MinValue };
            foreach (var p in parts)
                for (int i = 0; i < p.vertices.Length; i++)
                {
                    low[i % 3] = Math.Min(low[i % 3], p.vertices[i]);
                    high[i % 3] = Math.Max(high[i % 3], p.vertices[i]);
                }
            return low[0] <= high[0];
        }

        public static FbxFile Read(byte[] data)
        {
            var top = Nodes(data);
            var file = new FbxFile();
            var models = new Dictionary<long, Part>();
            var meshes = new Dictionary<long, Node>();
            foreach (var node in top.First(n => n.name == "Objects").children)
            {
                if (node.name == "Material") file.materials.Add(NameOf(node));
                if (node.name == "Geometry") meshes[(long)node.values[0]] = node;
                if (node.name != "Model") continue;
                var part = new Part { name = NameOf(node) };
                foreach (var p in node.children.Where(c => c.name == "Properties70").SelectMany(c => c.children))
                {
                    string key = (string)p.values[0];
                    if (key == "joint") part.joint = (string)p.values[4];
                    if (key == "Lcl Translation") (part.moveX, part.moveY, part.moveZ) = ((double)p.values[4], (double)p.values[5], (double)p.values[6]);
                    if (key == "Lcl Rotation" && p.values.Skip(4).Any(v => Math.Abs((double)v) > 1e-6)) throw new FormatException($"{part.name} is turned, which this can't read");
                    if (key == "Lcl Scaling" && p.values.Skip(4).Any(v => Math.Abs((double)v - 1) > 1e-4)) throw new FormatException($"{part.name} is scaled, which this can't read");
                }
                models[(long)node.values[0]] = part;
                file.parts.Add(part);
            }

            var shapes = new List<(Node mesh, Part part)>();
            foreach (var c in top.First(n => n.name == "Connections").children)
            {
                if ((string)c.values[0] != "OO" || !models.TryGetValue((long)c.values[2], out var parent)) continue;
                if (models.TryGetValue((long)c.values[1], out var child)) child.parent = parent;
                if (meshes.TryGetValue((long)c.values[1], out var mesh)) shapes.Add((mesh, parent));
            }
            foreach (var part in file.parts)
                for (var p = part; p != null; p = p.parent) { part.x -= p.moveX; part.y += p.moveY; part.z += p.moveZ; }
            foreach (var (mesh, part) in shapes) AddMesh(mesh, part);
            return file;
        }

        static string NameOf(Node node) => ((string)node.values[1]).Split('\0')[0];

        static void AddMesh(Node mesh, Part part)
        {
            var corners = (double[])mesh.children.First(c => c.name == "Vertices").values[0];
            var faces = (int[])mesh.children.First(c => c.name == "PolygonVertexIndex").values[0];
            part.vertices = new double[corners.Length];
            for (int i = 0; i + 2 < corners.Length; i += 3)
            {
                part.vertices[i] = part.x - corners[i];
                part.vertices[i + 1] = part.y + corners[i + 1];
                part.vertices[i + 2] = part.z + corners[i + 2];
            }
            var triangles = new List<int>();
            int start = 0;
            for (int i = 0; i < faces.Length; i++)
            {
                if (faces[i] >= 0) continue;
                faces[i] = ~faces[i]; // how the format marks the last corner of a face
                for (int k = start + 1; k < i; k++) triangles.AddRange(new[] { faces[start], faces[k], faces[k + 1] });
                start = i + 1;
            }
            part.triangles = triangles.ToArray();
        }

        // ---------- The format ----------

        sealed class Node
        {
            public string name;
            public readonly List<object> values = new List<object>();
            public readonly List<Node> children = new List<Node>();
        }

        static List<Node> Nodes(byte[] data)
        {
            const int header = 27;
            if (data.Length < header || Encoding.ASCII.GetString(data, 0, 18) != "Kaydara FBX Binary") throw new FormatException("not a binary .fbx file");
            using var reader = new BinaryReader(new MemoryStream(data));
            reader.BaseStream.Position = 23;
            bool wide = reader.ReadUInt32() >= 7500;
            var nodes = new List<Node>();
            while (ReadNode(reader, wide) is Node node) nodes.Add(node);
            return nodes;
        }

        static Node ReadNode(BinaryReader r, bool wide)
        {
            long end = wide ? r.ReadInt64() : r.ReadUInt32(), count = wide ? r.ReadInt64() : r.ReadUInt32();
            if (wide) r.ReadInt64(); else r.ReadUInt32();
            var node = new Node { name = Encoding.ASCII.GetString(r.ReadBytes(r.ReadByte())) };
            if (end == 0) return null; // closes a list
            for (int i = 0; i < count; i++) node.values.Add(ReadValue(r));
            while (r.BaseStream.Position < end && ReadNode(r, wide) is Node child) node.children.Add(child);
            r.BaseStream.Position = end;
            return node;
        }

        static object ReadValue(BinaryReader r)
        {
            char type = (char)r.ReadByte();
            switch (type)
            {
                case 'Y': return (long)r.ReadInt16();
                case 'C': return r.ReadByte() != 0;
                case 'I': return (long)r.ReadInt32();
                case 'L': return r.ReadInt64();
                case 'F': return (double)r.ReadSingle();
                case 'D': return r.ReadDouble();
                case 'S': return Encoding.UTF8.GetString(r.ReadBytes(r.ReadInt32()));
                case 'R': return r.ReadBytes(r.ReadInt32());
            }
            int length = r.ReadInt32(), packed = r.ReadInt32(), size = r.ReadInt32();
            byte[] bytes = r.ReadBytes(size);
            if (type != 'd' && type != 'i') return null; // nothing here needs the others
            if (packed == 1)
            {
                // Two bytes of zlib header, then what .NET calls deflate.
                using var unpack = new DeflateStream(new MemoryStream(bytes, 2, bytes.Length - 2), CompressionMode.Decompress);
                var plain = new MemoryStream();
                unpack.CopyTo(plain);
                bytes = plain.ToArray();
            }
            Array values = type == 'd' ? (Array)new double[length] : new int[length];
            Buffer.BlockCopy(bytes, 0, values, 0, length * (type == 'd' ? 8 : 4));
            return values;
        }
    }
}
