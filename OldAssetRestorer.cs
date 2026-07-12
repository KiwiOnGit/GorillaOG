using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using BepInEx.Logging;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.Rendering;

namespace GorillaOG
{
    internal sealed class OldAssetRestorer
    {
        internal static OldAssetRestorer Instance { get; private set; }

        private readonly string root;
        private readonly ManualLogSource log;
        private readonly Dictionary<string, string> textureFiles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> modelFiles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Texture2D> textures = new Dictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, AudioClip> sounds = new Dictionary<string, AudioClip>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Mesh> models = new Dictionary<string, Mesh>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<int> processedMaterials = new HashSet<int>();
        private readonly HashSet<int> processedBehaviours = new HashSet<int>();
        private readonly HashSet<int> processedMeshRenderers = new HashSet<int>();
        private bool loaded;

        internal OldAssetRestorer(string root, ManualLogSource log)
        {
            this.root = root;
            this.log = log;
            Instance = this;
        }

        internal bool TryGetTextureEx(string key, out Texture2D texture)
        {
            EnsureLoaded();
            return TryGetTexture(key, out texture);
        }

        internal bool TryGetModelEx(string key, out Mesh mesh)
        {
            EnsureLoaded();
            return TryGetModel(key, out mesh);
        }

        internal void Apply()
        {
            try
            {
                EnsureLoaded();
                int textureCount = Plugin.RestoreTextures.Value ? ApplyTextures() : 0;
                int soundCount = Plugin.RestoreSounds.Value ? ApplySounds() : 0;
                int modelCount = Plugin.RestoreModels.Value ? ApplyModels() : 0;
                int forestCount = Plugin.RestoreForestMaterials.Value ? ApplyForestMaterialFixes() : 0;
                if (textureCount + soundCount + modelCount + forestCount > 0)
                    log.LogInfo($"Restored {textureCount} texture slots, {soundCount} sound slots, {modelCount} model slots, and {forestCount} forest materials.");
            }
            catch (Exception ex)
            {
                log.LogError($"Old asset refresh failed: {ex}");
            }
        }

        internal System.Collections.IEnumerator LoadCompressedAudio()
        {
            EnsureLoaded();
            string directory = Path.Combine(root, "Audio");
            if (!Directory.Exists(directory)) yield break;
            foreach (string file in Directory.GetFiles(directory, "*.ogg", SearchOption.AllDirectories))
            {
                string key = AssetKey(file);
                if (sounds.ContainsKey(key)) continue;
                using (UnityWebRequest request = UnityWebRequestMultimedia.GetAudioClip(new Uri(file).AbsoluteUri, AudioType.OGGVORBIS))
                {
                    yield return request.SendWebRequest();
                    if (request.result != UnityWebRequest.Result.Success)
                    {
                        log.LogWarning($"Could not load old sound '{file}': {request.error}");
                        continue;
                    }
                    AudioClip clip = DownloadHandlerAudioClip.GetContent(request);
                    if (clip != null)
                    {
                        clip.name = key;
                        sounds[key] = clip;
                    }
                }
            }
            log.LogInfo($"Compressed old audio loading complete; {sounds.Count} clips are available.");
            Apply();
        }

        private void EnsureLoaded()
        {
            if (loaded) return;
            loaded = true;
            if (!Directory.Exists(root))
            {
                log.LogWarning($"Old asset directory does not exist: {root}");
                return;
            }

            LoadFiles(Path.Combine(root, "Textures"), new[] { ".png", ".jpg", ".jpeg" }, IndexTexture);
            LoadFiles(Path.Combine(root, "Audio"), new[] { ".wav" }, LoadAudio);
            LoadFiles(Path.Combine(root, "Models"), new[] { ".obj" }, IndexModel);
            LoadFiles(Path.Combine(root, "Models"), new[] { ".glb" }, IndexModel);
            log.LogInfo($"Indexed {textureFiles.Count} old textures and {modelFiles.Count} old models; loaded {sounds.Count} PCM sounds.");
        }

        private static string AssetKey(string path)
        {
            string key = Path.GetFileNameWithoutExtension(path);
            int duplicateMarker = key.LastIndexOf("__", StringComparison.Ordinal);
            if (duplicateMarker > 0 && int.TryParse(key.Substring(duplicateMarker + 2), out _))
                key = key.Substring(0, duplicateMarker);
            return key.Replace("(Clone)", string.Empty).Trim();
        }

        private void LoadFiles(string directory, string[] extensions, Action<string, string> loader)
        {
            if (!Directory.Exists(directory)) return;
            foreach (string file in Directory.GetFiles(directory, "*", SearchOption.AllDirectories))
            {
                string extension = Path.GetExtension(file);
                bool supported = false;
                foreach (string candidate in extensions)
                    supported |= extension.Equals(candidate, StringComparison.OrdinalIgnoreCase);
                if (!supported) continue;

                string key = AssetKey(file);
                try { loader(key, file); }
                catch (Exception ex) { log.LogWarning($"Could not load old asset '{file}': {ex.Message}"); }
            }
        }

        private void IndexTexture(string key, string path)
        {
            if (!textureFiles.ContainsKey(key)) textureFiles.Add(key, path);
        }

        private bool TryGetTexture(string key, out Texture2D texture)
        {
            if (textures.TryGetValue(key, out texture)) return true;
            if (!textureFiles.TryGetValue(key, out string path)) return false;
            Texture2D created = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!ImageConversion.LoadImage(created, File.ReadAllBytes(path), false))
            {
                UnityEngine.Object.Destroy(created);
                texture = null;
                return false;
            }
            created.name = key;
            created.filterMode = FilterMode.Point;
            created.wrapMode = TextureWrapMode.Repeat;
            created.anisoLevel = 0;
            textures.Add(key, created);
            texture = created;
            return true;
        }

        private void LoadAudio(string key, string path)
        {
            if (!sounds.ContainsKey(key))
                sounds.Add(key, WavReader.Load(path, key));
        }

        private void IndexModel(string key, string path)
        {
            if (!modelFiles.ContainsKey(key)) modelFiles.Add(key, path);
        }

        private bool TryGetModel(string key, out Mesh mesh)
        {
            if (models.TryGetValue(key, out mesh)) return true;
            if (!modelFiles.TryGetValue(key, out string path)) return false;
            mesh = Path.GetExtension(path).Equals(".glb", StringComparison.OrdinalIgnoreCase)
                ? GlbReader.Load(path, key)
                : ObjReader.Load(path, key);
            models.Add(key, mesh);
            return true;
        }

        // A handful of world textures were renamed at the TEXTURE level between 2022 and now
        // even though the material keeping them is otherwise unchanged (e.g. Ground.mat's own
        // texture is now "BeachCliffWall" instead of "ground"/"dirt"). Tried only when a direct
        // name match fails.
        private static readonly Dictionary<string, string> TextureNameAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "BeachCliffWall", "ground" },
        };

        private int ApplyTextures()
        {
            int changed = 0;
            foreach (Material material in Resources.FindObjectsOfTypeAll<Material>())
            {
                if (material == null || !processedMaterials.Add(material.GetInstanceID())) continue;
                string[] properties;
                try { properties = material.GetTexturePropertyNames(); }
                catch { continue; }

                bool matchedByTexture = false;
                foreach (string property in properties)
                {
                    Texture current;
                    try { current = material.GetTexture(property); }
                    catch { continue; }
                    if (current == null) continue;
                    string name = current.name.Replace("(Clone)", string.Empty).Trim();
                    if (TryGetTexture(name, out Texture2D old) ||
                        (TextureNameAliases.TryGetValue(name, out string alias) && TryGetTexture(alias, out old)))
                    {
                        material.SetTexture(property, old);
                        changed++;
                        matchedByTexture = true;
                    }
                }

                // Fallback for materials whose texture object was renamed/re-imported but the
                // MATERIAL itself kept its original name (e.g. a material literally called
                // "lightfur" using a texture Unity now calls something else internally) --
                // only tried when no property matched by texture name, so a real texture-name
                // match always wins.
                if (!matchedByTexture)
                {
                    string materialName = material.name.Replace("(Clone)", string.Empty).Trim();
                    if (TryGetTexture(materialName, out Texture2D byMaterialName))
                    {
                        if (material.HasProperty("_MainTex")) { material.SetTexture("_MainTex", byMaterialName); changed++; }
                        else if (material.HasProperty("_BaseMap")) { material.SetTexture("_BaseMap", byMaterialName); changed++; }
                    }
                }
            }
            return changed;
        }

        // World/stump materials (bark, wood, metal, some rock/dirt variants) moved from a
        // per-material named Texture2D to a shared Texture2DArray "atlas" referenced by slice
        // index (_BaseMap_Atlas/_BaseMap_AtlasSlice on GorillaTag_UberShader, gated by the
        // _USE_TEX_ARRAY_ATLAS toggle keyword) -- their _BaseMap is empty, so no texture NAME
        // ever exists for ApplyTextures() to match against. Matched by MATERIAL name instead,
        // injecting a real old texture into _BaseMap directly and turning the atlas keyword
        // off so the shader actually reads it. "Stump" has no confident old-texture match and
        // is intentionally left out rather than guessed.
        // Additions below this line were found by cross-referencing each current-game
        // material's _BaseMap_Atlas texture GUID + _BaseMap_AtlasSlice index against
        // gorillatextureloader's Remaps.json (a separate, GPL-3.0 community mod's own
        // per-atlas slice table) -- two materials sharing both the same atlas GUID AND
        // slice index as an already-confirmed entry are a real match, not a name guess.
        // Matching slice index alone (different atlas GUID) is coincidental and was
        // discarded. "Stump" has no old-side texture file anywhere in OldAssets/
        // RuntimeAssets and is deliberately left unmapped rather than guessed.
        private static readonly Dictionary<string, string> ForestAtlasMaterialTextures = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "bark", "bark" },
            { "bark_0", "bark" },
            { "Ranked_Bark", "bark" },
            { "TreeBark", "bark" },
            { "Bark_Tile", "bark" },
            { "Bark_Tile_Original", "bark" },
            { "woodensupport", "woodensupport" },
            { "Wood", "woodshelf" },
            { "metalbare", "metalbare" },
            { "Metal", "shelfmetal" },
            { "C_DirtA", "dirt" },
            { "C_RockWallA", "rockwall2" },

            // Confirmed via matching atlas-slice index against Remaps.json (same atlas as
            // C_DirtA/bark_0, slice 998 == Remaps.json's "ground":998).
            { "pitground", "ground" },
            { "pitground_smalltile", "ground" },
            { "pitgroundgrass", "ground" },

            // Confirmed via matching atlas GUID + slice index against C_RockWallA (slice 2
            // on the same atlas).
            { "C_RockWallE", "rockwall2" },
            { "C_RockWallE_Underwater", "rockwall2" },
            { "B_CaveWall_Underwater", "rockwall2" },

            // Exact old-side filename match (RuntimeAssets/Textures) -- not slice-confirmed,
            // but the safest possible guess since the same-named old texture exists and was
            // clearly authored for this exact surface.
            { "canyon1", "canyon1" },
            { "canyon2", "canyon2" },
            { "canyon3", "canyon3" },
            { "canyon5", "canyon5" },
            { "cavewall1", "cavewall1" },
            { "minewall", "minewall" },
            { "iceground", "iceground" },
        };

        private int ApplyForestMaterialFixes()
        {
            int changed = 0;
            List<string> unmapped = new List<string>();
            foreach (Material material in Resources.FindObjectsOfTypeAll<Material>())
            {
                if (material == null) continue;
                string name = material.name.Replace("(Clone)", string.Empty).Trim();

                if (!ForestAtlasMaterialTextures.TryGetValue(name, out string textureKey))
                {
                    // Diagnostic only: HasProperty("_USE_TEX_ARRAY_ATLAS") is true for almost
                    // every material in the game (any material on GorillaTag_UberShader
                    // declares the property, whether it's actually used or not -- a real
                    // playtest log showed 964 "unmapped" hits this way, including hats, tools
                    // and VFX that were never forest/atlas materials at all). The real signal
                    // is whether the keyword is actually ENABLED and an atlas texture is
                    // actually bound -- that's a much smaller, actionable list.
                    bool looksLikeRealAtlasUser =
                        material.HasProperty("_USE_TEX_ARRAY_ATLAS") &&
                        material.IsKeywordEnabled("_USE_TEX_ARRAY_ATLAS") &&
                        material.HasProperty("_BaseMap_Atlas") &&
                        material.GetTexture("_BaseMap_Atlas") != null;
                    if (looksLikeRealAtlasUser && !unmapped.Contains(name))
                        unmapped.Add(name);
                    continue;
                }
                if (!TryGetTexture(textureKey, out Texture2D old)) continue;

                if (material.HasProperty("_BaseMap")) material.SetTexture("_BaseMap", old);
                if (material.HasProperty("_MainTex")) material.SetTexture("_MainTex", old);
                if (material.HasProperty("_USE_TEX_ARRAY_ATLAS")) material.SetFloat("_USE_TEX_ARRAY_ATLAS", 0f);
                material.DisableKeyword("_USE_TEX_ARRAY_ATLAS");
                changed++;
            }

            if (unmapped.Count > 0)
                log.LogInfo($"ApplyForestMaterialFixes: {unmapped.Count} atlas material(s) still unmapped: {string.Join(", ", unmapped)}");

            return changed;
        }

        private int ApplySounds()
        {
            int changed = 0;
            foreach (AudioSource source in Resources.FindObjectsOfTypeAll<AudioSource>())
            {
                if (source?.clip != null && sounds.TryGetValue(source.clip.name, out AudioClip old) && source.clip != old)
                {
                    source.clip = old;
                    changed++;
                }
            }

            foreach (MonoBehaviour behaviour in Resources.FindObjectsOfTypeAll<MonoBehaviour>())
            {
                if (behaviour == null || !processedBehaviours.Add(behaviour.GetInstanceID())) continue;
                for (Type type = behaviour.GetType(); type != null && type != typeof(MonoBehaviour); type = type.BaseType)
                {
                    foreach (FieldInfo field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    {
                        try
                        {
                            if (field.FieldType == typeof(AudioClip))
                            {
                                AudioClip clip = (AudioClip)field.GetValue(behaviour);
                                if (clip != null && sounds.TryGetValue(clip.name, out AudioClip old) && clip != old)
                                {
                                    field.SetValue(behaviour, old);
                                    changed++;
                                }
                            }
                            else if (field.FieldType == typeof(AudioClip[]))
                            {
                                AudioClip[] clips = (AudioClip[])field.GetValue(behaviour);
                                if (clips == null) continue;
                                for (int i = 0; i < clips.Length; i++)
                                    if (clips[i] != null && sounds.TryGetValue(clips[i].name, out AudioClip old) && clips[i] != old)
                                    {
                                        clips[i] = old;
                                        changed++;
                                    }
                            }
                        }
                        catch { }
                    }
                }
            }
            return changed;
        }

        private int ApplyModels()
        {
            int changed = 0;
            foreach (MeshFilter filter in Resources.FindObjectsOfTypeAll<MeshFilter>())
            {
                if (filter == null || !processedMeshRenderers.Add(filter.GetInstanceID())) continue;
                Mesh current = filter.sharedMesh;
                if (current != null && TryGetModel(current.name, out Mesh old) && current != old)
                {
                    filter.sharedMesh = old;
                    changed++;
                }
            }

            if (!Plugin.RestoreSkinnedModels.Value) return changed;
            foreach (SkinnedMeshRenderer renderer in Resources.FindObjectsOfTypeAll<SkinnedMeshRenderer>())
            {
                if (renderer == null || !processedMeshRenderers.Add(renderer.GetInstanceID())) continue;
                Mesh current = renderer.sharedMesh;
                if (current != null && TryGetModel(current.name, out Mesh old) && old.vertexCount == current.vertexCount)
                {
                    Mesh replacement = UnityEngine.Object.Instantiate(current);
                    replacement.name = current.name + " (GorillaOG)";
                    replacement.vertices = old.vertices;
                    if (old.normals.Length == old.vertexCount) replacement.normals = old.normals;
                    if (old.uv.Length == old.vertexCount) replacement.uv = old.uv;
                    replacement.RecalculateBounds();
                    renderer.sharedMesh = replacement;
                    changed++;
                }
            }
            return changed;
        }
    }

    internal static class GlbReader
    {
        internal static Mesh Load(string path, string name)
        {
            byte[] file = File.ReadAllBytes(path);
            if (file.Length < 20 || BitConverter.ToUInt32(file, 0) != 0x46546C67 || BitConverter.ToUInt32(file, 4) != 2)
                throw new InvalidDataException("Not a glTF 2.0 binary file.");

            int offset = 12;
            byte[] jsonBytes = null;
            byte[] bin = null;
            while (offset + 8 <= file.Length)
            {
                int length = BitConverter.ToInt32(file, offset);
                uint type = BitConverter.ToUInt32(file, offset + 4);
                offset += 8;
                if (offset + length > file.Length) throw new InvalidDataException("Invalid GLB chunk length.");
                if (type == 0x4E4F534A)
                {
                    jsonBytes = new byte[length];
                    Buffer.BlockCopy(file, offset, jsonBytes, 0, length);
                }
                else if (type == 0x004E4942)
                {
                    bin = new byte[length];
                    Buffer.BlockCopy(file, offset, bin, 0, length);
                }
                offset += length;
            }
            if (jsonBytes == null || bin == null) throw new InvalidDataException("GLB JSON or BIN chunk is missing.");

            JObject root = JObject.Parse(System.Text.Encoding.UTF8.GetString(jsonBytes).TrimEnd('\0', ' ', '\r', '\n', '\t'));
            JObject primitive = (JObject)root["meshes"]?[0]?["primitives"]?[0];
            if (primitive == null) throw new InvalidDataException("GLB contains no mesh primitive.");
            JObject attributes = (JObject)primitive["attributes"];

            Vector3[] vertices = ReadVec3(root, bin, (int)attributes["POSITION"], true);
            Vector3[] normals = attributes["NORMAL"] == null ? null : ReadVec3(root, bin, (int)attributes["NORMAL"], true);
            Vector2[] uv = attributes["TEXCOORD_0"] == null ? null : ReadVec2(root, bin, (int)attributes["TEXCOORD_0"]);
            int[] indices = primitive["indices"] == null ? Sequential(vertices.Length) : ReadIndices(root, bin, (int)primitive["indices"]);
            for (int i = 0; i + 2 < indices.Length; i += 3)
            {
                int swap = indices[i + 1];
                indices[i + 1] = indices[i + 2];
                indices[i + 2] = swap;
            }

            Mesh mesh = new Mesh { name = name };
            if (vertices.Length > 65535) mesh.indexFormat = IndexFormat.UInt32;
            mesh.vertices = vertices;
            mesh.triangles = indices;
            if (normals != null && normals.Length == vertices.Length) mesh.normals = normals; else mesh.RecalculateNormals();
            if (uv != null && uv.Length == vertices.Length) mesh.uv = uv;
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Vector3[] ReadVec3(JObject root, byte[] bin, int accessorIndex, bool flipX)
        {
            Accessor accessor = GetAccessor(root, accessorIndex);
            if (accessor.ComponentType != 5126) throw new NotSupportedException("GLB vectors must use float components.");
            Vector3[] result = new Vector3[accessor.Count];
            for (int i = 0; i < result.Length; i++)
            {
                int at = accessor.Offset + i * accessor.Stride;
                float x = BitConverter.ToSingle(bin, at);
                result[i] = new Vector3(flipX ? -x : x, BitConverter.ToSingle(bin, at + 4), BitConverter.ToSingle(bin, at + 8));
            }
            return result;
        }

        private static Vector2[] ReadVec2(JObject root, byte[] bin, int accessorIndex)
        {
            Accessor accessor = GetAccessor(root, accessorIndex);
            if (accessor.ComponentType != 5126) throw new NotSupportedException("GLB UVs must use float components.");
            Vector2[] result = new Vector2[accessor.Count];
            for (int i = 0; i < result.Length; i++)
            {
                int at = accessor.Offset + i * accessor.Stride;
                result[i] = new Vector2(BitConverter.ToSingle(bin, at), 1f - BitConverter.ToSingle(bin, at + 4));
            }
            return result;
        }

        private static int[] ReadIndices(JObject root, byte[] bin, int accessorIndex)
        {
            Accessor accessor = GetAccessor(root, accessorIndex);
            int[] result = new int[accessor.Count];
            for (int i = 0; i < result.Length; i++)
            {
                int at = accessor.Offset + i * accessor.Stride;
                if (accessor.ComponentType == 5121) result[i] = bin[at];
                else if (accessor.ComponentType == 5123) result[i] = BitConverter.ToUInt16(bin, at);
                else if (accessor.ComponentType == 5125) result[i] = checked((int)BitConverter.ToUInt32(bin, at));
                else throw new NotSupportedException($"Unsupported GLB index component type {accessor.ComponentType}.");
            }
            return result;
        }

        private struct Accessor { internal int Offset, Stride, Count, ComponentType; }

        private static Accessor GetAccessor(JObject root, int index)
        {
            JObject accessor = (JObject)root["accessors"][index];
            JObject view = (JObject)root["bufferViews"][(int)accessor["bufferView"]];
            int componentType = (int)accessor["componentType"];
            int components = Components((string)accessor["type"]);
            int componentSize = componentType == 5121 ? 1 : (componentType == 5123 ? 2 : 4);
            return new Accessor
            {
                Offset = ((int?)view["byteOffset"] ?? 0) + ((int?)accessor["byteOffset"] ?? 0),
                Stride = (int?)view["byteStride"] ?? componentSize * components,
                Count = (int)accessor["count"],
                ComponentType = componentType
            };
        }

        private static int Components(string type) => type == "SCALAR" ? 1 : (type == "VEC2" ? 2 : (type == "VEC3" ? 3 : 4));
        private static int[] Sequential(int count) { int[] values = new int[count]; for (int i = 0; i < count; i++) values[i] = i; return values; }
    }

    internal static class WavReader
    {
        internal static AudioClip Load(string path, string name)
        {
            byte[] data = File.ReadAllBytes(path);
            if (data.Length < 44 || ReadAscii(data, 0, 4) != "RIFF" || ReadAscii(data, 8, 4) != "WAVE")
                throw new InvalidDataException("Not a RIFF/WAVE file.");

            int offset = 12, format = 1, channels = 1, sampleRate = 44100, bits = 16;
            int dataOffset = -1, dataLength = 0;
            while (offset + 8 <= data.Length)
            {
                string chunk = ReadAscii(data, offset, 4);
                int size = BitConverter.ToInt32(data, offset + 4);
                int body = offset + 8;
                if (body + size > data.Length) break;
                if (chunk == "fmt ")
                {
                    format = BitConverter.ToInt16(data, body);
                    channels = BitConverter.ToInt16(data, body + 2);
                    sampleRate = BitConverter.ToInt32(data, body + 4);
                    bits = BitConverter.ToInt16(data, body + 14);
                }
                else if (chunk == "data")
                {
                    dataOffset = body;
                    dataLength = size;
                    break;
                }
                offset = body + size + (size & 1);
            }
            if (dataOffset < 0) throw new InvalidDataException("WAVE data chunk is missing.");

            int bytesPerSample = bits / 8;
            int sampleCount = dataLength / bytesPerSample;
            float[] samples = new float[sampleCount];
            for (int i = 0; i < sampleCount; i++)
            {
                int at = dataOffset + i * bytesPerSample;
                if (format == 3 && bits == 32) samples[i] = BitConverter.ToSingle(data, at);
                else if (bits == 8) samples[i] = (data[at] - 128) / 128f;
                else if (bits == 16) samples[i] = BitConverter.ToInt16(data, at) / 32768f;
                else if (bits == 24)
                {
                    int value = data[at] | (data[at + 1] << 8) | (data[at + 2] << 16);
                    if ((value & 0x800000) != 0) value |= unchecked((int)0xFF000000);
                    samples[i] = value / 8388608f;
                }
                else throw new NotSupportedException($"Unsupported WAVE encoding: format {format}, {bits} bits.");
            }

            AudioClip clip = AudioClip.Create(name, sampleCount / channels, channels, sampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private static string ReadAscii(byte[] data, int offset, int count) => System.Text.Encoding.ASCII.GetString(data, offset, count);
    }

    internal static class ObjReader
    {
        private struct VertexKey : IEquatable<VertexKey>
        {
            internal int V, T, N;
            public bool Equals(VertexKey other) => V == other.V && T == other.T && N == other.N;
            public override bool Equals(object obj) => obj is VertexKey other && Equals(other);
            public override int GetHashCode() => ((V * 397) ^ T) * 397 ^ N;
        }

        internal static Mesh Load(string path, string name)
        {
            List<Vector3> sourceV = new List<Vector3>();
            List<Vector2> sourceT = new List<Vector2>();
            List<Vector3> sourceN = new List<Vector3>();
            List<Vector3> vertices = new List<Vector3>();
            List<Vector2> uvs = new List<Vector2>();
            List<Vector3> normals = new List<Vector3>();
            List<int> triangles = new List<int>();
            Dictionary<VertexKey, int> map = new Dictionary<VertexKey, int>();

            foreach (string raw in File.ReadLines(path))
            {
                string line = raw.Trim();
                if (line.StartsWith("v ", StringComparison.Ordinal))
                {
                    string[] p = Split(line, 4);
                    sourceV.Add(new Vector3(F(p[1]), F(p[2]), F(p[3])));
                }
                else if (line.StartsWith("vt ", StringComparison.Ordinal))
                {
                    string[] p = Split(line, 3);
                    sourceT.Add(new Vector2(F(p[1]), F(p[2])));
                }
                else if (line.StartsWith("vn ", StringComparison.Ordinal))
                {
                    string[] p = Split(line, 4);
                    sourceN.Add(new Vector3(F(p[1]), F(p[2]), F(p[3])));
                }
                else if (line.StartsWith("f ", StringComparison.Ordinal))
                {
                    string[] p = Split(line, 0);
                    int first = Resolve(p[1], sourceV, sourceT, sourceN, vertices, uvs, normals, map);
                    int previous = Resolve(p[2], sourceV, sourceT, sourceN, vertices, uvs, normals, map);
                    for (int i = 3; i < p.Length; i++)
                    {
                        int next = Resolve(p[i], sourceV, sourceT, sourceN, vertices, uvs, normals, map);
                        triangles.Add(first); triangles.Add(previous); triangles.Add(next);
                        previous = next;
                    }
                }
            }

            Mesh mesh = new Mesh { name = name };
            if (vertices.Count > 65535) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            if (uvs.Count == vertices.Count) mesh.SetUVs(0, uvs);
            if (sourceN.Count > 0 && normals.Count == vertices.Count) mesh.SetNormals(normals); else mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static int Resolve(string token, List<Vector3> sv, List<Vector2> st, List<Vector3> sn,
            List<Vector3> v, List<Vector2> t, List<Vector3> n, Dictionary<VertexKey, int> map)
        {
            string[] parts = token.Split('/');
            VertexKey key = new VertexKey
            {
                V = Index(parts, 0, sv.Count),
                T = Index(parts, 1, st.Count),
                N = Index(parts, 2, sn.Count)
            };
            if (map.TryGetValue(key, out int existing)) return existing;
            int index = v.Count;
            v.Add(sv[key.V]);
            t.Add(key.T >= 0 ? st[key.T] : Vector2.zero);
            n.Add(key.N >= 0 ? sn[key.N] : Vector3.zero);
            map.Add(key, index);
            return index;
        }

        private static int Index(string[] parts, int i, int count)
        {
            if (i >= parts.Length || string.IsNullOrEmpty(parts[i])) return -1;
            int value = int.Parse(parts[i], CultureInfo.InvariantCulture);
            return value < 0 ? count + value : value - 1;
        }

        private static float F(string value) => float.Parse(value, CultureInfo.InvariantCulture);
        private static string[] Split(string value, int count) => value.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
    }
}
