using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace DuskersAPI
{
    /// <summary>Owns generated assets and instances. One scene by default, at most one mod lifetime.</summary>
    public sealed partial class AssetScope : IDisposable
    {
        private readonly ModContext owner;
        private readonly IDisposable lease, sceneChange;
        private readonly List<Action> releases = new List<Action>();
        private struct BurstInstance
        {
            internal AssetScope Owner;
            internal GameObject Root;
            internal float End;
        }
        private static readonly List<BurstInstance> bursts = new List<BurstInstance>();
        public bool IsDisposed { get; private set; }
        public bool KeepAcrossScenes { get; }

        public AssetScope(ModContext owner, bool keepAcrossScenes = false)
        {
            if (owner == null) throw new ArgumentNullException(nameof(owner));
            GameThread.Require();
            owner.Check();
            this.owner = owner;
            KeepAcrossScenes = keepAcrossScenes;
            if (!keepAcrossScenes)
            {
                var scene = SceneManager.GetActiveScene();
                sceneChange = Api.SceneChanged.Subscribe(owner, change =>
                {
                    if (SceneManager.GetActiveScene() != scene) Dispose();
                }, int.MaxValue);
            }
            lease = owner.OnDispose(Release);
        }

        private void Check()
        {
            if (IsDisposed) throw new ObjectDisposedException(nameof(AssetScope));
            owner.Check();
        }

        private T Created<T>(T value) where T : Object
        {
            if (value == null) throw new InvalidOperationException("Unity could not create the asset.");
            releases.Add(() => { if (value != null) Object.Destroy(value); });
            if (value is GameObject)
            {
                if (KeepAcrossScenes) Object.DontDestroyOnLoad(value);
            }
            else value.hideFlags |= HideFlags.DontUnloadUnusedAsset;
            return value;
        }

        /// <summary>Load a compatible Unity bundle. Its loaded assets are released with this scope.</summary>
        public AssetBundle LoadBundle(string path)
        {
            Check();
            if (!File.Exists(path)) throw new FileNotFoundException("Asset bundle not found.", path);
            var bundle = AssetBundle.LoadFromFile(Path.GetFullPath(path));
            if (bundle == null) throw new InvalidDataException("Unable to load bundle " + path);
            releases.Add(() => { if (bundle != null) bundle.Unload(true); });
            return bundle;
        }

        public GameObject Spawn(GameObject prefab, Vector3 position, Quaternion rotation)
        {
            Check();
            if (prefab == null || !Valid(position) || !Valid(new Vector3(rotation.x, rotation.y, rotation.z)) ||
                !World.Finite(rotation.w) || !World.Positive(Quaternion.Dot(rotation, rotation)))
                throw new ArgumentException("Supply a prefab, finite position and rotation.");
            return Created((GameObject)Object.Instantiate(prefab, position, rotation));
        }

        public Texture2D LoadTexture(byte[] image)
        {
            Check();
            if (image == null || image.Length < 8 || !(image[0] == 137 && image[1] == 80 && image[2] == 78 &&
                image[3] == 71 || image[0] == 255 && image[1] == 216 && image[2] == 255))
                throw new InvalidDataException("Supply PNG or JPEG bytes.");
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                if (!texture.LoadImage(image)) throw new InvalidDataException("Invalid image.");
                return Created(texture);
            }
            catch { Object.Destroy(texture); throw; }
        }

        public Sprite CreateSprite(Texture2D texture, float pixelsPerUnit = 100)
        {
            Check();
            if (texture == null || !World.Positive(pixelsPerUnit))
                throw new ArgumentException("Supply a texture and positive pixels per unit.");
            return Created(Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height),
                new Vector2(0.5f, 0.5f), pixelsPerUnit));
        }

        public Material CreateMaterial(Shader shader, Texture texture = null, Color? color = null)
        {
            Check();
            if (shader == null || !shader.isSupported) throw new ArgumentException("Shader unavailable.");
            var material = new Material(shader);
            try
            {
                if (texture != null)
                {
                    if (!material.HasProperty("_MainTex")) throw new ArgumentException("Shader has no _MainTex.");
                    material.mainTexture = texture;
                }
                if (color.HasValue)
                {
                    if (!material.HasProperty("_Color")) throw new ArgumentException("Shader has no _Color.");
                    material.color = color.Value;
                }
                return Created(material);
            }
            catch { Object.Destroy(material); throw; }
        }

        private static bool Valid(Vector3 value) =>
            World.Finite(value.x) && World.Finite(value.y) && World.Finite(value.z);

        public GameObject Model(Vector3[] vertices, int[] triangles, Material material, Vector2[] uv = null)
        {
            Check();
            if (vertices == null || vertices.Length < 3 || vertices.Length > 65535 || Array.Exists(vertices, v => !Valid(v)) ||
                triangles == null || triangles.Length == 0 || triangles.Length % 3 != 0 ||
                Array.Exists(triangles, i => i < 0 || i >= vertices.Length) || material == null ||
                uv != null && (uv.Length != vertices.Length || Array.Exists(uv, v => !Valid(v))))
                throw new ArgumentException("Use a material, 3 to 65535 vertices, valid triangle indices and one UV per vertex.");
            var mesh = Created(new Mesh());
            mesh.vertices = vertices;
            mesh.triangles = triangles;
            if (uv != null) mesh.uv = uv;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            var model = Created(new GameObject(owner.Id + " model", typeof(MeshFilter), typeof(MeshRenderer)));
            model.GetComponent<MeshFilter>().sharedMesh = mesh;
            model.GetComponent<MeshRenderer>().sharedMaterial = material;
            return model;
        }

        public ParticleSystem Burst(Vector3 position, Material material, Color color, int count = 12, float seconds = 1)
        {
            Check();
            if (!Valid(position) || material == null || count < 1 || count > 1024 || !(seconds > 0 && seconds <= 600))
                throw new ArgumentException("Supply a material, finite position, 1 to 1024 particles and up to 600 seconds.");
            var root = new GameObject(owner.Id + " effect");
            // The Unity 5 player can flush a delayed Destroy before the burst finishes.
            bursts.Add(new BurstInstance { Owner = this, Root = root, End = Time.time + seconds });
            if (KeepAcrossScenes) Object.DontDestroyOnLoad(root);
            root.transform.position = position;
            var particles = root.AddComponent<ParticleSystem>();
            particles.Stop();
            particles.loop = false;
            particles.playOnAwake = false;
            var emission = particles.emission;
            emission.enabled = false;
            particles.startColor = color;
            particles.startLifetime = seconds;
            particles.startSize = 0.2f;
            particles.startSpeed = 1;
            particles.maxParticles = count;
            root.GetComponent<ParticleSystemRenderer>().sharedMaterial = material;
            particles.Play();
            particles.Emit(count);
            return particles;
        }

        internal static void ExpireBursts(AssetScope closing = null)
        {
            if (bursts.Count == 0) return;
            float now = Time.time;
            for (int i = bursts.Count - 1; i >= 0; i--)
            {
                var burst = bursts[i];
                if (burst.Owner != closing && burst.Root != null && now < burst.End) continue;
                bursts.RemoveAt(i);
                if (burst.Root != null) Object.Destroy(burst.Root);
            }
        }

        public void Dispose()
        {
            if (IsDisposed) return;
            GameThread.Require();
            lease.Dispose();
        }

        private void Release()
        {
            IsDisposed = true;
            sceneChange?.Dispose();
            ExpireBursts(this);
            for (int i = releases.Count - 1; i >= 0; i--)
            {
                try { releases[i](); }
                catch (Exception error) { owner.Report("asset cleanup", error); }
            }
            releases.Clear();
        }
    }
}
