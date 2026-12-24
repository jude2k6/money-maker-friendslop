using Downhill.Rules.Mountain;
using Downhill.Settings;
using Downhill.Sound;
using UnityEngine;
using UnityEngine.Rendering;

namespace Downhill.World
{
    /// <summary>
    /// The storm coming down the mountain behind the team: a wall of cloud, a darkening sky, snow and wind. Only looks
    /// and sounds: it never touches a car, a player or the run. What it does when it catches someone is undecided, and
    /// NetworkStorm.PlayerCaught is where that would go.
    ///
    /// Whoever keeps the stage's clock calls <see cref="Follow"/> and <see cref="Clear"/>: NetworkStorm online, and
    /// MountainTestDrive in its scene. MountainWeather adds this and draws it, together with the fog and light, so
    /// that only one thing sets those.
    /// </summary>
    [RequireComponent(typeof(MountainBuilder))]
    public class MountainStorm : MonoBehaviour
    {
        public StormConfig config = new StormConfig();
        [Tooltip("The sky and the fog inside the storm, by day and by night.")]
        public Color daySky = new Color(0.33f, 0.37f, 0.42f), nightSky = new Color(0.035f, 0.045f, 0.07f);
        [Tooltip("The wall of cloud. Darker than the sky by day, and a little paler by night, or it couldn't be seen.")]
        public Color dayWall = new Color(0.19f, 0.21f, 0.26f), nightWall = new Color(0.07f, 0.08f, 0.11f);
        public Color daySnow = new Color(0.92f, 0.95f, 1f, 0.8f), nightSnow = new Color(0.4f, 0.44f, 0.52f, 0.7f);
        [Tooltip("What is left of the sunlight and the ambient light inside it.")]
        [Range(0f, 1f)] public float sunlight = 0.35f, ambient = 0.6f;
        [Tooltip("Flakes a second inside it.")]
        public float snowfall = 500f;
        [Range(0f, 1f)] public float windVolume = 0.5f, roarVolume = 0.8f;

        // The wall, metres. It stands well past both sides of the mountain.
        const float Tall = 260f, Buried = 80f, PastSides = 300f, CloudSize = 200f, CloudSpeed = 9f;
        const float RoarCarries = 700f;
        const int SampleRate = 22050, WindSeconds = 6;
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor"), BaseMap = Shader.PropertyToID("_BaseMap");

        /// <summary>The one in the scene, if any.</summary>
        public static MountainStorm Current { get; private set; }

        /// <summary>There is a storm on the mountain we are looking at, however far off.</summary>
        public bool Here => root.activeSelf;
        /// <summary>For the player on this machine, or null while the storm is far off.</summary>
        public string Warning { get; private set; }

        MountainBuilder mountain;
        MountainLayout shownOn;
        StormView view;
        bool blowing;
        int stage;
        float seconds, stormSeconds;
        double ahead;
        StormWarning warned;
        int warnedMetres;
        Vector3 lastEye;

        // Kept out of the mountain, which clears away its children when it is rebuilt.
        GameObject root;
        Transform wall, dome, flakes, roarAt;
        Material wallMaterial, domeMaterial, flakeMaterial;
        ParticleSystem snow;
        AudioSource wind, roar;
        AudioClip windClip;
        Texture2D cloudPicture, flakePicture;
        Mesh wallShape, domeShape;

        void Awake()
        {
            mountain = GetComponent<MountainBuilder>();
            Make();
        }

        void OnEnable() => Current = this;

        void OnDisable()
        {
            if (Current == this) Current = null;
            Hide();
        }

        void OnDestroy()
        {
            Destroy(root);
            foreach (var made in new Object[] { wallMaterial, domeMaterial, flakeMaterial, windClip, cloudPicture, flakePicture, wallShape, domeShape })
                if (made != null) Destroy(made);
        }

        // ---------- The clock ----------

        /// <summary>The team is on this stage, counting from 0, and set off this long ago. Call it every frame.</summary>
        public void Follow(int stageIndex, float secondsSince, float secondsToSweep)
        {
            blowing = true;
            stage = stageIndex;
            seconds = secondsSince;
            stormSeconds = secondsToSweep;
        }

        /// <summary>Nobody is driving, so there is no storm: in a camp, at the garage or between mountains. It fades out.</summary>
        public void Clear() => blowing = false;

        // ---------- Called by MountainWeather ----------

        /// <summary>Moves the storm on, and says how it seems from here. Follow it with Paint if it is Here.</summary>
        public StormEffect Step(Camera cam, bool onMountain)
        {
            var layout = mountain.Layout;
            if (layout != shownOn)
            {
                shownOn = layout;
                view = default;
            }
            if (layout == null || !isActiveAndEnabled) { Hide(); return default; }

            bool on = blowing && stage >= 0 && stage < layout.Stages.Length;
            view.Step(on, on ? StormMath.StationAt(layout.Stages[stage], seconds, stormSeconds, config) : view.Station, StormMath.Gathered(seconds, config), Time.deltaTime);
            if (!onMountain || cam == null || view.Strength <= 0f) { Hide(); return default; }

            if (!root.activeSelf)
            {
                root.SetActive(true);
                lastEye = cam.transform.position;
                wind.Play();
                roar.Play();
            }
            // The layout's own space, as the online mountain isn't at the world's origin.
            ahead = transform.InverseTransformPoint(cam.transform.position).z - StormMath.ZAt(layout.Trail, view.Station);
            Warn(StormMath.Warning(ahead, view.Strength, config));
            return StormMath.Seen(ahead, view.Strength, config);
        }

        /// <param name="sky">The same colour as the fog, or the far end of the mountain would stand out against it.</param>
        public void Paint(Camera cam, in StormEffect effect, Color sky, bool night)
        {
            var layout = mountain.Layout;
            Vector3 eye = cam.transform.position, eyeHere = transform.InverseTransformPoint(eye);
            float width = (float)layout.TotalWidth, z = eyeHere.z - (float)ahead;

            var under = layout.Trail.PointAt(System.Math.Max(0, view.Station)); // the trail, so that bumps don't shake it
            float ground = (float)layout.HeightAt(under.X, under.Z);
            float slide = Mathf.Repeat(Time.time * CloudSpeed, CloudSize);
            wall.SetPositionAndRotation(transform.TransformPoint(new Vector3(-PastSides - slide, ground - Buried, z)), transform.rotation);
            Tint(wall, wallMaterial, night ? nightWall : dayWall, effect.Wall);

            dome.position = eye;
            dome.localScale = Vector3.one * (cam.farClipPlane * 0.9f);
            Tint(dome, domeMaterial, sky, effect.Sky);

            Fall(cam, eye, effect.Snow, night);

            // Heard from where the player is, which isn't where the camera is while they watch someone else.
            Vector3 ear = Ears.At != null ? transform.InverseTransformPoint(Ears.At.position) : eyeHere;
            float blows = StormMath.Seen(ear.z - z, view.Strength, config).Wind;
            wind.volume = windVolume * blows * blows * SoundStage.Others;
            roarAt.position = transform.TransformPoint(new Vector3(Mathf.Clamp(ear.x, 0f, width), ear.y, Mathf.Min(ear.z, z)));
            roar.volume = roarVolume * view.Strength * SoundStage.Others;
        }

        static void Tint(Transform thing, Material material, Color color, float alpha)
        {
            bool seen = material != null && alpha > 0.002f;
            if (thing.gameObject.activeSelf != seen) thing.gameObject.SetActive(seen);
            if (!seen) return;
            color.a *= alpha;
            material.SetColor(BaseColor, color);
        }

        void Fall(Camera cam, Vector3 eye, float amount, bool night)
        {
            Vector3 speed = Time.deltaTime > 0f ? (eye - lastEye) / Time.deltaTime : Vector3.zero;
            lastEye = eye;
            if (speed.sqrMagnitude > 80f * 80f) { speed = Vector3.zero; snow.Clear(); } // put somewhere else
            // Ahead of where the camera is going and upwind of it, so that flakes are there by the time it is.
            flakes.position = eye + speed * 0.8f + cam.transform.forward * 12f - Wind * 0.8f;
            var emission = snow.emission;
            // Fewer flakes on a lower preset, each bigger, so that they hide as much of the view.
            float share = GraphicsQuality.Look.snowShare, bigger = 1f / Mathf.Sqrt(share);
            emission.rateOverTime = flakeMaterial != null ? snowfall * share * amount : 0f;
            var main = snow.main;
            main.startSize = new ParticleSystem.MinMaxCurve(0.05f * bigger, 0.13f * bigger);
            if (flakeMaterial != null) flakeMaterial.SetColor(BaseColor, night ? nightSnow : daySnow);
        }

        /// <summary>Down the mountain, from the storm. Metres a second.</summary>
        Vector3 Wind => transform.rotation * new Vector3(2f, -4f, 13f);

        void Warn(StormWarning warning)
        {
            int metres = warning == StormWarning.None || warning == StormWarning.Inside ? 0 : StormMath.Rounded(ahead);
            if (warning == warned && metres == warnedMetres) return;
            warned = warning;
            warnedMetres = metres;
            Warning = StormMath.Text(warning, metres);
        }

        void Hide()
        {
            Warn(StormWarning.None);
            if (root == null || !root.activeSelf) return;
            snow.Clear();
            root.SetActive(false); // stops the sounds too
        }

        // ---------- Making it ----------

        void Make()
        {
            root = new GameObject("Storm");
            root.SetActive(false);
            var source = mountain.catalogue != null ? mountain.catalogue.stormMaterial : null;
            if (source == null) Debug.LogWarning("The catalogue has no storm material, so the storm is only fog, light and wind. Run Downhill > Build Mountain Scene.", this);

            cloudPicture = Picture(StormCloud.Size, StormCloud.Thickness, TextureWrapMode.Repeat);
            flakePicture = Picture(16, (x, y) => Mathf.Clamp01(1.3f - new Vector2(x - 7.5f, y - 7.5f).magnitude / 6f), TextureWrapMode.Clamp);
            wallShape = WallShape((float)mountain.DefaultWidth);
            domeShape = DomeShape();
            // Drawn in this order: the sky behind everything, then the wall, then the snow.
            dome = Sheet("Sky", domeShape, domeMaterial = Copy(source, null, -20));
            wall = Sheet("Wall", wallShape, wallMaterial = Copy(source, cloudPicture, -10));
            MakeSnow(flakeMaterial = Copy(source, flakePicture, 10));

            windClip = AudioClip.Create("StormWind", SampleRate * WindSeconds, 1, SampleRate, false);
            windClip.SetData(StormSound.Wind(SampleRate, WindSeconds), 0);
            wind = Speaker("Wind", 1f, 0f);
            roar = Speaker("Roar", 0.55f, 1f); // slower, so deeper
            roarAt = roar.transform;
        }

        /// <summary>A copy keeps the shader variant of the material in the catalogue, which is the one builds include.</summary>
        static Material Copy(Material source, Texture picture, int order)
        {
            if (source == null) return null;
            var copy = new Material(source);
            if (picture != null) copy.SetTexture(BaseMap, picture);
            copy.renderQueue = source.renderQueue + order;
            return copy;
        }

        Transform Sheet(string name, Mesh shape, Material material)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = shape;
            var look = go.AddComponent<MeshRenderer>();
            look.sharedMaterial = material;
            Plain(look);
            return go.transform;
        }

        static void Plain(Renderer look)
        {
            look.shadowCastingMode = ShadowCastingMode.Off;
            look.receiveShadows = false;
            look.lightProbeUsage = LightProbeUsage.Off;
            look.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        AudioSource Speaker(string name, float pitch, float fromPlace)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root.transform, false);
            var source = go.AddComponent<AudioSource>();
            source.clip = windClip;
            source.loop = true;
            source.playOnAwake = false;
            source.pitch = pitch;
            source.volume = 0f;
            source.spatialBlend = fromPlace;
            source.dopplerLevel = 0f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 20f;
            source.maxDistance = RoarCarries;
            return source;
        }

        void MakeSnow(Material material)
        {
            var go = new GameObject("Snow");
            go.transform.SetParent(root.transform, false);
            flakes = go.transform;
            snow = go.AddComponent<ParticleSystem>();
            var main = snow.main;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = 2.2f;
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.13f);
            main.maxParticles = 1500;
            var emission = snow.emission;
            emission.rateOverTime = 0f;
            var shape = snow.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(55f, 24f, 55f);
            var drift = snow.velocityOverLifetime;
            drift.enabled = true;
            drift.space = ParticleSystemSimulationSpace.World;
            Vector3 blown = Wind;
            drift.x = new ParticleSystem.MinMaxCurve(blown.x - 2f, blown.x + 2f);
            drift.y = new ParticleSystem.MinMaxCurve(blown.y - 1.5f, blown.y + 1.5f);
            drift.z = new ParticleSystem.MinMaxCurve(blown.z - 3f, blown.z + 3f);
            var look = go.GetComponent<ParticleSystemRenderer>();
            look.renderMode = ParticleSystemRenderMode.Stretch;
            look.velocityScale = 0.02f;
            look.lengthScale = 1f;
            look.sharedMaterial = material;
            look.enabled = material != null;
            Plain(look);
        }

        static Texture2D Picture(int size, System.Func<int, int, float> alpha, TextureWrapMode wrap)
        {
            var picture = new Texture2D(size, size, TextureFormat.RGBA32, true) { wrapMode = wrap };
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++) pixels[y * size + x] = new Color(1f, 1f, 1f, alpha(x, y));
            picture.SetPixels(pixels);
            picture.Apply(true, true);
            return picture;
        }

        /// <summary>
        /// Three billowing sheets, one behind the other, that thin out to nothing at the top. Everything repeats every
        /// CloudSize metres, so the wall can drift sideways for ever by sliding that far and starting again.
        /// </summary>
        static Mesh WallShape(float mountainWidth)
        {
            const int sheets = 3, rows = 6, perCloud = 8;
            int columns = Mathf.CeilToInt((mountainWidth + 2f * PastSides) / CloudSize + 1f) * perCloud;
            var points = new Vector3[sheets * (rows + 1) * (columns + 1)];
            var uvs = new Vector2[points.Length];
            var colors = new Color[points.Length];
            var triangles = new int[sheets * rows * columns * 6];
            int p = 0, t = 0;
            for (int s = 0; s < sheets; s++) // the furthest up the mountain first, as that is behind the others
            for (int r = 0; r <= rows; r++)
            for (int c = 0; c <= columns; c++, p++)
            {
                float x = c * CloudSize / perCloud, up = r / (float)rows, turn = c % perCloud * 2f * Mathf.PI / perCloud;
                float bulge = 14f * Mathf.Sin(turn + s * 2f + r * 1.3f), crest = up * 25f * Mathf.Sin(turn * 2f + s);
                points[p] = new Vector3(x, up * Tall + crest, (s - sheets + 1) * 28f + bulge * 0.7f + up * up * 35f); // leans over whoever is below
                uvs[p] = new Vector2(x / CloudSize + s * 0.37f, up * Tall / CloudSize + s * 0.21f);
                colors[p] = new Color(1f, 1f, 1f, 1f - Mathf.SmoothStep(0f, 1f, (up - 0.45f) / 0.55f));
                if (r == rows || c == columns) continue;
                int next = p + columns + 1;
                triangles[t++] = p; triangles[t++] = next; triangles[t++] = p + 1;
                triangles[t++] = p + 1; triangles[t++] = next; triangles[t++] = next + 1;
            }
            return Shape("StormWall", points, uvs, colors, triangles);
        }

        /// <summary>A ball 1 m in radius to look at from the inside.</summary>
        static Mesh DomeShape()
        {
            const int rings = 8, sides = 16;
            var points = new Vector3[(rings + 1) * (sides + 1)];
            var colors = new Color[points.Length];
            var triangles = new int[rings * sides * 6];
            int p = 0, t = 0;
            for (int r = 0; r <= rings; r++)
            for (int s = 0; s <= sides; s++, p++)
            {
                float down = r * Mathf.PI / rings, round = s * 2f * Mathf.PI / sides;
                points[p] = new Vector3(Mathf.Sin(down) * Mathf.Cos(round), Mathf.Cos(down), Mathf.Sin(down) * Mathf.Sin(round));
                colors[p] = Color.white;
                if (r == rings || s == sides) continue;
                int next = p + sides + 1;
                triangles[t++] = p; triangles[t++] = p + 1; triangles[t++] = next;
                triangles[t++] = p + 1; triangles[t++] = next + 1; triangles[t++] = next;
            }
            return Shape("StormSky", points, new Vector2[points.Length], colors, triangles);
        }

        static Mesh Shape(string name, Vector3[] points, Vector2[] uvs, Color[] colors, int[] triangles)
        {
            var mesh = new Mesh { name = name, vertices = points, uv = uvs, colors = colors, triangles = triangles };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
