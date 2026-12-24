using System;
using System.Collections.Generic;
using Downhill.Cargo;
using Downhill.Cars;
using Downhill.OnFoot;
using Downhill.Rules.Mountain;
using Downhill.Sound;
using UnityEngine;

namespace Downhill.World
{
    /// <summary>
    /// Everything that moves on a mountain by itself: animals, rockslides and the logging truck. Where they start
    /// comes from the seed, so it is the same on every machine. From there the machine simulating the cars runs
    /// them, near players only, and NetworkMountainLife tells the rest. MountainBuilder adds it.
    ///
    /// All its sums are in the mountain's own space, as the online game's mountain isn't at the world's origin.
    /// </summary>
    [RequireComponent(typeof(MountainBuilder))]
    public class MountainLife : MonoBehaviour
    {
        // Metres. Placeholders.
        const float RunNear = 120f, SeenFrom = 220f, AnimatedFrom = 90f, RocksStay = 250f;
        const float LookEvery = 0.25f;
        const int RestReports = 4; // how many still things each send mentions, so late joiners hear of all of them in seconds

        /// <summary>The one in the scene, if any.</summary>
        public static MountainLife Current { get; private set; }

        static bool remote;
        /// <summary>True on network clients: show what the host says and run nothing.</summary>
        public static bool Remote
        {
            get => remote;
            set
            {
                if (remote == value) return;
                remote = value;
                if (Current != null) Current.StartAgain(); // whatever they did alone didn't happen
            }
        }

        public MountainLayout Layout { get; private set; }
        public AudioClip Horn { get; private set; }
        public AudioClip Rumble { get; private set; }
        /// <summary>Tells this mountain from the last one in messages.</summary>
        public ushort Tag { get; private set; }

        struct Player { public Vector3 at; public double station, right; public bool onTrail; }

        MountainBuilder builder;
        Transform root;
        Animal[] animals = new Animal[0];                // by id. Null until their stage is built
        SlidingRocks[] rockOwner = new SlidingRocks[0];  // by id, less the number of animals
        readonly Dictionary<int, Animal> runaways = new Dictionary<int, Animal>(); // by cargo id. Their own ids follow the rocks'
        readonly List<SlidingRocks> slides = new List<SlidingRocks>();
        readonly List<AnimalMind.Threat> threats = new List<AnimalMind.Threat>();
        readonly List<Player> players = new List<Player>();
        readonly HashSet<int> made = new HashSet<int>(); // stages
        readonly List<AudioSource> squeals = new List<AudioSource>(); // the runaways'
        TruckRoute route;
        TruckTimetable timetable;
        LoggingTruck truck;
        TruckDriver driver; // the host's, while a truck is out
        LifeTrack truckTrack; // a client's. Only x is used, as metres driven
        double truckTop, truckFrom;
        bool honking;
        float lookIn;
        int nextRest;

        void Awake()
        {
            builder = GetComponent<MountainBuilder>();
            Horn = Sound("Horn", LifeSounds.Horn());
            Rumble = Sound("Rumble", LifeSounds.Rumble());
        }

        static AudioClip Sound(string name, float[] samples)
        {
            var clip = AudioClip.Create(name, samples.Length, 1, LifeSounds.SampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        void OnEnable()
        {
            Current = this;
            builder.StageReady += OnStageReady;
        }

        void OnDisable()
        {
            if (Current == this) Current = null;
            builder.StageReady -= OnStageReady;
        }

        void OnDestroy()
        {
            Destroy(Horn);
            Destroy(Rumble);
        }

        // ---------- Places ----------

        /// <summary>World to mountain.</summary>
        public Vector3 ToMap(Vector3 world) => transform.InverseTransformPoint(world);

        /// <summary>The ground here, in the mountain's space.</summary>
        public Vector3 Ground(MapPoint p) => new Vector3((float)p.X, (float)Layout.HeightAt(p.X, p.Z), (float)p.Z);

        /// <summary>Roughly which way is up from the ground here, in the mountain's space.</summary>
        public Vector3 GroundNormal(MapPoint p)
        {
            const double d = 0.6;
            float acrossX = (float)(Layout.HeightAt(p.X + d, p.Z) - Layout.HeightAt(p.X - d, p.Z)), acrossZ = (float)(Layout.HeightAt(p.X, p.Z + d) - Layout.HeightAt(p.X, p.Z - d));
            return new Vector3(-acrossX, 2f * (float)d, -acrossZ).normalized;
        }

        /// <summary>The logging truck while it is out, or null.</summary>
        public LoggingTruck TruckOut => truck != null && truck.gameObject.activeSelf ? truck : null;

        /// <summary>The rocks that are there now, with their numbers for SlidingRocks.LookOf.</summary>
        public IEnumerable<(int number, Transform rock)> RocksOut()
        {
            foreach (var slide in slides)
                for (int i = 0; i < slide.Count; i++)
                    if (slide.Rolling(i) is Transform rock) yield return (slide.FirstId - animals.Length + i, rock);
        }

        public Animal FindAnimal(int id) => id >= 0 && id < animals.Length ? animals[id] : null;

        // ---------- Livestock that has broken out ----------

        /// <summary>
        /// Whether the run has this piece of cargo running about loose. NetworkRun answers on every machine, and what
        /// it says goes: a runaway it doesn't know of is taken away. Null where there is no run.
        /// </summary>
        public static Func<int, bool> OnTheRun;

        const float SquealCarries = 90f;

        /// <summary>The runaway that is this piece of cargo, or null.</summary>
        public Animal FindRunaway(int cargoId) => runaways.TryGetValue(cargoId, out var animal) ? animal : null;

        /// <summary>On the host: puts a pig where its crate broke, in the world. NetworkRun has already made it the run's business.</summary>
        public void LetLoose(int cargoId, Vector3 world)
        {
            KeepUp();
            if (Layout == null || runaways.ContainsKey(cargoId)) return;
            Vector3 at = ToMap(world);
            at.y = Mathf.Max(at.y, Ground(new MapPoint(at.x, at.z)).y + 0.1f);
            AddRunaway(cargoId, at).SetNear(true, true, true);
        }

        Animal AddRunaway(int cargoId, Vector3 at)
        {
            var looks = builder.catalogue.animals;
            var animal = Animal.MakeRunaway(this, (int)AnimalKind.Pig < looks.Length ? looks[(int)AnimalKind.Pig] : null, root,
                animals.Length + rockOwner.Length + cargoId, AnimalKind.Pig, at, cargoId);
            var voice = AddSound(animal.gameObject, LiveCargo.Squeal, SquealCarries);
            voice.playOnAwake = true; // each time it comes near enough to be there
            voice.volume = SoundStage.Others;
            runaways.Add(cargoId, animal);
            squeals.Add(voice);
            return animal;
        }

        /// <summary>Takes away those that have been caught or left behind.</summary>
        public void ClearRunaways()
        {
            List<int> gone = null;
            foreach (int id in runaways.Keys)
                if (OnTheRun == null || !OnTheRun(id)) (gone ??= new List<int>()).Add(id);
            if (gone == null) return;
            foreach (int id in gone)
            {
                if (runaways[id] != null) Destroy(runaways[id].gameObject);
                runaways.Remove(id);
            }
        }

        // ---------- Coming and going ----------

        /// <summary>Notices a new mountain. The builder destroys everything on the old one, and that includes our things.</summary>
        void KeepUp()
        {
            if (Layout == builder.Layout) return;
            Clear();
            Layout = builder.Layout;
            if (Layout == null) return;

            int count = 0, rocks = 0;
            foreach (var stage in Layout.Stages)
            {
                foreach (var herd in stage.Herds) count += herd.Animals.Length;
                foreach (var slide in stage.Rockslides) rocks += slide.Radii.Length;
            }
            animals = new Animal[count];
            rockOwner = new SlidingRocks[rocks];
            ulong seed = Layout.Seed;
            Tag = (ushort)(seed ^ seed >> 16 ^ seed >> 32 ^ seed >> 48 ^ (ulong)Layout.MountainNumber * 40503);
            route = new TruckRoute(Layout);
            timetable = new TruckTimetable(seed + (ulong)Layout.MountainNumber);
            root = new GameObject("Life").transform;
            root.SetParent(transform, false);
            for (int i = 0; i < builder.StagesReady; i++) AddStage(i);
        }

        void Clear()
        {
            if (root != null) Destroy(root.gameObject);
            root = null;
            truck = null;
            driver = null;
            truckTrack = default;
            animals = new Animal[0];
            rockOwner = new SlidingRocks[0];
            runaways.Clear();
            slides.Clear();
            made.Clear();
            Layout = null;
        }

        void StartAgain()
        {
            Clear();
            KeepUp();
        }

        void OnStageReady(int stage)
        {
            KeepUp();
            if (Layout != null) AddStage(stage);
        }

        void AddStage(int index)
        {
            if (!made.Add(index)) return;
            int animal = 0, rock = 0;
            foreach (var stage in Layout.Stages)
            {
                bool now = stage.Index == index;
                foreach (var herd in stage.Herds)
                foreach (var at in herd.Animals)
                {
                    if (now)
                    {
                        var looks = builder.catalogue.animals;
                        var prefab = (int)herd.Kind < looks.Length ? looks[(int)herd.Kind] : null;
                        if (prefab == null) Debug.LogWarning($"The catalogue has no model for a {herd.Kind}. Run Downhill > Build Mountain Scene.", builder.catalogue);
                        animals[animal] = Animal.Make(this, prefab, root, animal, herd.Kind, at, Layout.Seed + (ulong)(animal * 7919));
                    }
                    animal++;
                }
                foreach (var slide in stage.Rockslides)
                {
                    if (now && Has(MountainModifiers.Rockslides))
                    {
                        var rocks = SlidingRocks.Make(this, builder.catalogue, root, slide, animals.Length + rock);
                        slides.Add(rocks);
                        for (int i = 0; i < rocks.Count; i++) rockOwner[rock + i] = rocks;
                    }
                    rock += slide.Radii.Length;
                }
            }
        }

        bool Has(MountainModifiers m) => (builder.Modifiers & m) != 0;

        LoggingTruck Truck()
        {
            if (truck == null) truck = LoggingTruck.Make(this, builder.catalogue, root, route, Has(MountainModifiers.Night) || Has(MountainModifiers.Fog));
            return truck;
        }

        // ---------- On the host ----------

        void FixedUpdate()
        {
            if (remote) return;
            KeepUp();
            if (Layout == null || made.Count == 0) return;
            float dt = Time.fixedDeltaTime;
            FindPlayers();
            foreach (var animal in animals) if (animal != null) animal.Tick(dt, threats);
            foreach (var animal in runaways.Values) animal.Tick(dt, threats);
            foreach (var slide in slides) RunSlide(slide, dt);
            if (Has(MountainModifiers.LoggingTruck)) RunTruck(dt);
        }

        void FindPlayers()
        {
            players.Clear();
            threats.Clear();
            foreach (var car in CarController.All)
            {
                // A parked car with nobody out of it is the wreck. Empty cars can frighten animals but keep nothing going.
                Notice(car.transform.position, car.Velocity, true, !car.Driverless && !car.parked);
                if (car.TryGetComponent(out CarBoarding boarding) && boarding.Walker != null)
                {
                    var walker = boarding.Walker;
                    // Animals don't run from one that is being ridden, or its whole herd would never stand still.
                    bool afoot = !walker.Riding;
                    Notice(walker.transform.position, afoot ? walker.Body.linearVelocity : Vector3.zero, false, true);
                }
            }
        }

        void Notice(Vector3 position, Vector3 velocity, bool car, bool player)
        {
            Vector3 p = ToMap(position), v = transform.InverseTransformDirection(velocity);
            threats.Add(new AnimalMind.Threat { x = p.x, z = p.z, vx = v.x, vz = v.z, car = car });
            if (!player) return;
            var who = new Player { at = p };
            who.onTrail = TruckRoute.Locate(Layout.Trail, new MapPoint(p.x, p.z), out who.station, out who.right);
            players.Add(who);
        }

        bool AnyoneWithin(Vector3 at, float metres)
        {
            foreach (var p in players) if ((p.at - at).sqrMagnitude < metres * metres) return true;
            return false;
        }

        void RunSlide(SlidingRocks slide, float dt)
        {
            bool coming = false;
            foreach (var p in players) coming |= p.onTrail && SlideClock.Notices(slide.Slide.Station, p.station);
            slide.Tick(dt, AnyoneWithin(slide.transform.localPosition, RocksStay), coming);
        }

        void RunTruck(float dt)
        {
            double lead = -1, highest = double.PositiveInfinity;
            foreach (var p in players)
            {
                if (!p.onTrail) continue;
                lead = Math.Max(lead, p.station);
                highest = Math.Min(highest, p.station);
            }
            if (driver == null)
            {
                foreach (var stage in Layout.Stages)
                {
                    if (lead < stage.StartStation || lead > stage.EndStation || !made.Contains(stage.Index)) continue;
                    if (!timetable.SetsOff(dt, lead, stage, out double from)) return;
                    driver = new TruckDriver { Station = from, Speed = TruckDriver.Cruise };
                    truckTop = stage.StartStation;
                    Truck().Show(true, from);
                    return;
                }
                return;
            }

            double gap = double.PositiveInfinity;
            foreach (var car in CarController.All) gap = Math.Min(gap, GapTo(car.transform.position));
            foreach (var p in players) if (p.onTrail) gap = Math.Min(gap, route.Gap(driver.Station, p.station, p.right));
            driver.Step(dt, gap, truckTop);
            truck.MoveTo(driver.Station, drive: true);
            honking = driver.Horn;

            Vector3 at = Ground(route.PointAt(driver.Station));
            float nearest = float.PositiveInfinity;
            if (players.Count == 0) return;
            foreach (var p in players) nearest = Mathf.Min(nearest, Vector3.Distance(p.at, at));
            if (!TruckTimetable.Finished(driver.Station, truckTop, highest, nearest)) return;
            driver = null;
            honking = false;
            truck.Show(false, 0);
        }

        double GapTo(Vector3 world)
        {
            Vector3 p = ToMap(world);
            return TruckRoute.Locate(Layout.Trail, new MapPoint(p.x, p.z), out double station, out double right)
                ? route.Gap(driver.Station, station, right) : double.PositiveInfinity;
        }

        /// <summary>
        /// What to tell clients now: everything that is moving, and a few of the things that have moved and stopped,
        /// taking turns. That way a client who has just joined, or lost a message, soon has it all.
        /// </summary>
        public void Report(LifeNews news)
        {
            news.entries.Clear();
            news.mountain = Tag;
            news.truck = driver != null;
            news.horn = honking;
            if (driver != null)
            {
                news.truckStation = driver.Station;
                news.truckSpeed = (float)driver.Speed;
            }
            foreach (var animal in runaways.Values) news.entries.Add(animal.Report()); // few, and worth keeping an eye on
            int total = animals.Length + rockOwner.Length;
            if (total == 0) return;
            for (int id = 0; id < total; id++)
                if (Report(id, out var entry, out bool busy) && busy) news.entries.Add(entry);
            for (int looked = 0, told = 0; looked < total && told < RestReports; looked++)
            {
                nextRest = (nextRest + 1) % total;
                if (!Report(nextRest, out var entry, out bool busy) || busy) continue;
                news.entries.Add(entry);
                told++;
            }
        }

        bool Report(int id, out LifeEntry entry, out bool busy)
        {
            entry = default;
            busy = false;
            if (id < animals.Length)
            {
                var animal = animals[id];
                if (animal == null || !animal.Moved) return false;
                entry = animal.Report();
                busy = animal.Busy;
                return true;
            }
            var rocks = rockOwner[id - animals.Length];
            return rocks != null && rocks.Report(id - rocks.FirstId, out entry, out busy);
        }

        // ---------- On clients ----------

        public void Hear(LifeNews news)
        {
            KeepUp();
            if (Layout == null || news.mountain != Tag || made.Count == 0) return; // still building it
            foreach (var entry in news.entries)
            {
                if (entry.id < animals.Length)
                {
                    if (animals[entry.id] != null) animals[entry.id].Hear(entry);
                }
                else if (entry.id - animals.Length < rockOwner.Length)
                {
                    var rocks = rockOwner[entry.id - animals.Length];
                    if (rocks != null) rocks.Hear(entry.id - rocks.FirstId, entry);
                }
                else
                {
                    int cargoId = entry.id - animals.Length - rockOwner.Length;
                    if (OnTheRun == null || !OnTheRun(cargoId)) continue; // old news
                    (FindRunaway(cargoId) ?? AddRunaway(cargoId, new Vector3(entry.x, entry.y, entry.z))).Hear(entry);
                }
            }
            honking = news.truck && news.horn;
            if (!news.truck)
            {
                if (truck != null) truck.Show(false, 0);
                return;
            }
            if (!Truck().gameObject.activeSelf)
            {
                truckFrom = news.truckStation;
                truckTrack = default;
                truck.Show(true, truckFrom);
            }
            truckTrack.Hear(new LifeEntry { x = (float)(truckFrom - news.truckStation) }, Time.time);
        }

        // ---------- Everywhere ----------

        void Update()
        {
            KeepUp();
            if (Layout == null) return;
            if (truck != null && truck.gameObject.activeSelf)
            {
                if (remote)
                {
                    truckTrack.Step(Time.deltaTime);
                    truck.MoveTo(truckFrom - truckTrack.x, drive: false);
                }
                truck.Honk(honking);
            }
            for (int i = squeals.Count - 1; i >= 0; i--)
                if (squeals[i] == null) squeals.RemoveAt(i);
                else squeals[i].volume = SoundStage.Others;

            lookIn -= Time.deltaTime;
            if (lookIn > 0f) return;
            lookIn = LookEvery;
            var cam = Camera.main;
            Vector3 eye = cam != null ? ToMap(cam.transform.position) : Vector3.positiveInfinity;
            foreach (var animal in animals) if (animal != null) Look(animal, eye);
            ClearRunaways();
            foreach (var animal in runaways.Values) Look(animal, eye);
        }

        void Look(Animal animal, Vector3 eye)
        {
            Vector3 at = animal.transform.localPosition;
            float away = Vector3.Distance(at, eye);
            animal.SetNear(!remote && AnyoneWithin(at, RunNear), away < SeenFrom, away < AnimatedFrom);
        }

        /// <summary>A looping sound that comes from a place.</summary>
        public AudioSource AddSound(GameObject at, AudioClip clip, float carries)
        {
            var source = at.AddComponent<AudioSource>();
            source.clip = clip;
            source.loop = true;
            source.playOnAwake = false;
            source.spatialBlend = 1f;
            source.dopplerLevel = 0f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 10f;
            source.maxDistance = carries;
            return source;
        }

        public static void Play(AudioSource source, bool on, float volume)
        {
            if (source == null) return;
            source.volume = volume * SoundStage.Others;
            if (on && !source.isPlaying) source.Play();
            else if (!on && source.isPlaying) source.Stop();
        }
    }
}
