using System.Collections;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering.PostProcessing;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

[BepInPlugin("local.minemogul.screenlighting", "Immersive Lighting", "0.8.28")]
public sealed class MineScreenLighting : BaseUnityPlugin
{
    private static ConfigEntry<bool> effectEnabled;
    private static ConfigEntry<float> intensity;
    private static ConfigEntry<float> radius;
    private static ConfigEntry<bool> glowEnabled;
    private static ConfigEntry<float> glowStrength;
    private static bool reported;
    private static BepInEx.Logging.ManualLogSource log;
    private Harmony harmony;
    private ConfigEntry<bool> bounceEnabled;
    private ConfigEntry<float> bounceStrength;
    private readonly Light[] bounceLights = new Light[5];
    private readonly List<BoxCollider> waterVolumes = new List<BoxCollider>();
    private bool waterVolumesDirty = true;
    private const float MaxBounceRange = 2.8f;
    private ConfigEntry<bool> smoothConveyorAmbient;
    private bool conveyorProbesDirty = true;
    private const int ConveyorProbeChunkSize = 12;
    private const int ConveyorProbeGridSize = 16;
    private readonly HashSet<BuildingObject> conveyorProbeBuildings = new HashSet<BuildingObject>();
    private readonly Dictionary<MeshRenderer, GameObject> originalConveyorProbes = new Dictionary<MeshRenderer, GameObject>();
    private readonly Dictionary<Vector3Int, LightProbeProxyVolume> conveyorProbeVolumes = new Dictionary<Vector3Int, LightProbeProxyVolume>();
    private readonly List<MeshRenderer> removedConveyorRenderers = new List<MeshRenderer>();
    private readonly List<Material> conveyorMaterials = new List<Material>();
    private static Camera playerCamera;
    private float nextUpdate;
    private PlayerController activePlayer;
    private Canvas toggleCanvas;
    private Text toggleLabel;
    private bool logToggleSample;
    private float nextEmitterScan;
    private static MineScreenLighting instance;
    private readonly Dictionary<Transform, Renderer> liveLiquids = new Dictionary<Transform, Renderer>();
    private readonly List<Transform> removedLiquids = new List<Transform>();
    private readonly Dictionary<Transform, Light> furnaceLights = new Dictionary<Transform, Light>();
    private readonly HashSet<Renderer> liquidRenderers = new HashSet<Renderer>();
    private readonly HashSet<Light> ownedFurnaceLights = new HashSet<Light>();
    private readonly Dictionary<Transform, FurnaceFrame> furnaceFrames = new Dictionary<Transform, FurnaceFrame>();
    private ConfigEntry<float> mushroomStrength;
    private ConfigEntry<float> caveGlowStrength;
    private ConfigEntry<float> skylightStrength;
    private readonly Dictionary<MeshRenderer, CaveGlowSource> caveGlowSources = new Dictionary<MeshRenderer, CaveGlowSource>();
    private readonly Dictionary<Material, Color> caveGlowColors = new Dictionary<Material, Color>();
    private readonly Dictionary<Light, Light> skylights = new Dictionary<Light, Light>();
    private readonly HashSet<Light> ownedNaturalLights = new HashSet<Light>();
    private readonly Plane[] caveGlowViewPlanes = new Plane[6];
    private readonly List<MeshRenderer> removedCaveGlowSources = new List<MeshRenderer>();
    private bool skylightsDirty = true;
    private const float SkylightIntensityScale = 1.75f;
    private const float DeepSkylightIntensityScale = 4.10f;
    private const float BerryMaxRangeScale = 1.17f;

    private enum CaveGlowKind
    {
        Mushroom,
        Berry,
        Diamond
    }

    private sealed class CaveGlowSource
    {
        public CaveGlowKind Kind;
        public Color Color;
        public Light Fill;
    }

    private sealed class FurnaceFrame
    {
        public bool Processing;

        public readonly List<Renderer> AnimatedLiquid = new List<Renderer>();
        public readonly List<CastingSurface> CastingSurfaces = new List<CastingSurface>();
    }

    private sealed class CastingSurface
    {
        public Renderer Renderer;
        public bool IsPool;
        public Light Light;
    }
    private MeshRenderer[] rendererScan;
    private int rendererScanIndex;
    private readonly HashSet<Renderer> discoveredEmitters = new HashSet<Renderer>();
    private readonly List<Renderer> nextEmitters = new List<Renderer>();
    private readonly Light[] emitterLights = new Light[3];
    private readonly Dictionary<Renderer, Light> indicatorLights = new Dictionary<Renderer, Light>();
    private readonly HashSet<Light> ownedIndicators = new HashSet<Light>();
    private readonly HashSet<Light> activeIndicators = new HashSet<Light>();
    private readonly List<Renderer> staleIndicators = new List<Renderer>();
    private readonly Dictionary<Renderer, Vector3> indicatorLocalPositions = new Dictionary<Renderer, Vector3>();
    private readonly Plane[] indicatorViewPlanes = new Plane[6];
    private static readonly System.Reflection.FieldInfo MinerIndicator =
        AccessTools.Field(typeof(AutoMiner), "_lightMeshRenderer");
    private readonly List<EmissionSource> indicatorSources = new List<EmissionSource>();
    private ConfigEntry<float> indicatorStrength;
    private ConfigEntry<bool> indicatorShadows;
    private ConfigEntry<bool> furnaceShadows;
    private const int EmitterShadowResolution = 256;
    private ConfigEntry<int> pixelIndicatorBudget;
    private readonly List<Renderer> knownEmitters = new List<Renderer>();
    private readonly Dictionary<Renderer, AutoMiner> minerIndicators = new Dictionary<Renderer, AutoMiner>();
    private readonly List<Material> emitterMaterials = new List<Material>();
    private int glowingLights;
    private readonly List<EmissionSource> emissionSources = new List<EmissionSource>();
    private static readonly System.Reflection.FieldInfo MiningLight =
        AccessTools.Field(typeof(PlayerController), "_miningHatLight");
    private static readonly System.Reflection.FieldInfo WorldHatLight =
        AccessTools.Field(typeof(ToolMiningHat), "_worldModelLight");
    private static readonly System.Reflection.FieldInfo ViewHatLight =
        AccessTools.Field(typeof(ToolMiningHat), "_viewModelLight");
    private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
    private static readonly int MainColor = Shader.PropertyToID("_Color");
    private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
    private static readonly int EmissiveColor = Shader.PropertyToID("_EmissiveColor");

    private struct EmissionSource
    {
        public Renderer Renderer;
        public Color Color;
        public float Distance;
        public bool Hot;
    }
    private static bool lightingEnabled;
    private ConfigEntry<KeyCode> toggleKey;
    private ConfigEntry<bool> animatedPlayerShadow;
    private MinerShadowAvatar playerShadow;
    private PlayerController shadowPlayer;
    private static ConfigEntry<bool> reflectionEnabled;
    private ConfigEntry<bool> probeFallback;
    private ConfigEntry<bool> lampShadows;
    private ReflectionProbe probe;
    private int probeRender = -1;
    private float nextProbe;
    private ConfigEntry<bool> pointLampShadows;
    private ConfigEntry<bool> replaceFlashlight;
    private Light replacedFlashlight;
    private Light restrictedViewFlashlight;
    private int originalViewFlashlightMask;
    private Light flashlightBeam;
    private Texture2D flashlightCookie;
    private Texture flashlightCookieSource;
    private Light shadowedHeldLantern;
    private bool originalHeldLanternCasterCull;
    private static readonly int ViewModelLayerMask = LayerMask.GetMask("ViewModel");
    private static readonly int FlashlightExcludedLayers = LayerMask.GetMask("UI", "BuildingGhost", "Player", "ViewModel");
    private ConfigEntry<bool> fullShadowDistance;
    private readonly Dictionary<Light, OriginalShadow> shadowedLamps = new Dictionary<Light, OriginalShadow>();
    private readonly List<Light> releasedShadowLamps = new List<Light>();
    private bool shadowDistanceOverridden;
    private float originalShadowDistance;
    private float appliedShadowDistance;

    private struct OriginalShadow
    {
        public int Resolution;
        public LightShadows AppliedShadows;
        public LightRenderMode RenderMode;
    }

    private void Awake()
    {
        instance = this;
        log = Logger;
        lightingEnabled = Config.Bind("General", "EnabledOnLaunch", true,
            "Initial state for all lighting effects. The in-game toggle lasts for the current session.").Value;
        toggleKey = Config.Bind("General", "ToggleKey", KeyCode.F8,
            "Toggle all Immersive Lighting effects for comparison.");
        effectEnabled = Config.Bind("Contact Shadows", "Enabled", true,
            "Add depth-based contact shadows on the player camera.");
        intensity = Config.Bind("Contact Shadows", "Intensity", 0.65f,
            new ConfigDescription("Shadow strength.", new AcceptableValueRange<float>(0.05f, 2f)));
        radius = Config.Bind("Contact Shadows", "Radius", 0.24f,
            new ConfigDescription("World-space sampling radius.", new AcceptableValueRange<float>(0.05f, 0.75f)));
        glowEnabled = Config.Bind("Lamp Glow", "Enabled", true,
            "Add a subtle glow around bright pixels on the player camera.");
        glowStrength = Config.Bind("Lamp Glow", "Strength", 0.20f,
            new ConfigDescription("Additional bloom intensity.", new AcceptableValueRange<float>(0.01f, 0.8f)));
        bounceEnabled = Config.Bind("Lamp Bounce", "Enabled", true,
            "Approximate one diffuse bounce from nearby lamps.");
        bounceStrength = Config.Bind("Lamp Bounce", "Strength", 0.12f,
            new ConfigDescription("Fraction of source brightness used as reflected fill.",
                new AcceptableValueRange<float>(0.01f, 0.3f)));
        reflectionEnabled = Config.Bind("Reflections", "Enabled", true,
            "Enable screen-space reflections on deferred cameras.");
        probeFallback = Config.Bind("Reflections", "ProbeFallback", true,
            "Use one small local reflection probe when the camera uses forward rendering.");
        lampShadows = Config.Bind("Lamp Shadows", "Enabled", true,
            "Enable persistent shadows on world spotlights that do not already cast them.");
        pointLampShadows = Config.Bind("Lamp Shadows", "PointLights", true,
            "Enable persistent low-resolution shadows on world point lights that do not already cast them.");
        replaceFlashlight = Config.Bind("Lamp Shadows", "Flashlight", true,
            "Use a focused, shadow-casting beam for the player's mining light.");
        fullShadowDistance = Config.Bind("Lamp Shadows", "UseCameraViewDistance", true,
            "Extend real-time shadows to the game camera's far plane while lamp shadows are enabled.");
        smoothConveyorAmbient = Config.Bind("Conveyor Lighting", "SmoothAmbient", true,
            "Interpolate ambient light across conveyor surfaces to reduce seams between belt pieces.");
        mushroomStrength = Config.Bind("Mushroom Glow", "Strength", 0.55f,
            new ConfigDescription("Strength of the local colored light around glowing mushrooms.",
                new AcceptableValueRange<float>(0f, 2f)));
        caveGlowStrength = Config.Bind("Cave Glow", "Strength", 0.55f,
            new ConfigDescription("Strength of the local colored light around glowing berries and diamond deposits.",
                new AcceptableValueRange<float>(0f, 2f)));
        skylightStrength = Config.Bind("Cave Skylights", "Strength", 0.55f,
            new ConfigDescription("Strength of the shadow-casting daylight at baked cave openings.",
                new AcceptableValueRange<float>(0f, 2f)));
        lampGain = Config.Bind("World Lamps", "IntensityMultiplier", 1.35f,
            new ConfigDescription("Steady brightness multiplier for world lamps, independent of camera position.",
                new AcceptableValueRange<float>(1f, 2f)));
        indicatorStrength = Config.Bind("Machine Indicators", "Strength", 1.6f,
            new ConfigDescription("Brightness of colored machine status lights.",
                new AcceptableValueRange<float>(0f, 4f)));
        indicatorShadows = Config.Bind("Machine Indicators", "CastShadows", true,
            "Let indicator lights cast hard shadows on nearby geometry. Disable to use the per-pixel light budget again.");
        furnaceShadows = Config.Bind("Furnace Glow", "CastShadows", true,
            "Let casting and blast furnace pour lights cast hard shadows.");
        pixelIndicatorBudget = Config.Bind("Performance", "PixelIndicatorBudget", 4,
            new ConfigDescription("Number of nearby indicators to prioritize for per-pixel lighting. Others use vertex lighting. Use -1 for all per-pixel.",
                new AcceptableValueRange<int>(-1, 32)));
        animatedPlayerShadow = Config.Bind("Player Shadow", "AnimatedBody", true,
            "Replace the game's capsule shadow with an animated miner silhouette.");
        harmony = new Harmony("local.minemogul.screenlighting");
        harmony.PatchAll(typeof(MineScreenLighting).Assembly);
        SceneManager.sceneLoaded += OnSceneLoaded;
        SceneManager.sceneUnloaded += OnSceneUnloaded;
        Logger.LogInfo("Immersive Lighting loaded.");
    }

    private void Update()
    {
        if (toggleKey.Value != KeyCode.None && Input.GetKeyDown(toggleKey.Value))
        {
            lightingEnabled = !lightingEnabled;
            nextUpdate = 0f;
            ShowToggleNotice();
            logToggleSample = lightingEnabled;
            Logger.LogInfo("Immersive Lighting " + (lightingEnabled ? "enabled." : "disabled."));
        }
        if (toggleCanvas && Time.unscaledTime >= noticeUntil) toggleCanvas.enabled = false;
        UpdateEmitterLights();
        if (Time.unscaledTime < nextUpdate) return;
        nextUpdate = Time.unscaledTime + 0.15f;
        if (!playerCamera || !playerCamera.isActiveAndEnabled)
        {
            activePlayer = FindFirstObjectByType<PlayerController>();
            playerCamera = activePlayer ? activePlayer.PlayerCamera : null;
            reported = false;
        }

        bool useBounce = lightingEnabled && bounceEnabled.Value;
        UpdateConveyorProbes(lightingEnabled && smoothConveyorAmbient.Value && playerCamera && activePlayer);
        bool useSpotShadows = lightingEnabled && lampShadows.Value;
        bool usePointShadows = lightingEnabled && pointLampShadows.Value;
        bool useFlashlightShadows = lightingEnabled && flashlightBeam && flashlightBeam.enabled;
        bool useIndicatorShadows = lightingEnabled && bounceEnabled.Value
            && indicatorShadows.Value && indicatorStrength.Value > 0f;
        bool useFurnaceShadows = lightingEnabled && bounceEnabled.Value && furnaceShadows.Value;
        bool useNaturalShadows = UpdateNaturalLights(lightingEnabled && playerCamera && activePlayer);
        UpdateShadowDistance(playerCamera && activePlayer && fullShadowDistance.Value
            && (useSpotShadows || usePointShadows || useFlashlightShadows || useIndicatorShadows || useFurnaceShadows || useNaturalShadows));
        if (!lightingEnabled || !playerCamera || !activePlayer)
        {
            SetUnusedLights(0);
            ReleaseUnusedShadows(false, false);
            if (probe) probe.enabled = false;
            RestoreWorldLamps();
            return;
        }

        float gain = lampGain.Value;
        if (gain <= 1f && adjustedLamps.Count > 0) RestoreWorldLamps();
        if (!useBounce && !useSpotShadows && !usePointShadows && gain <= 1f)
        {
            SetUnusedLights(0);
            ReleaseUnusedShadows(false, false);
            return;
        }
        ReleaseUnusedShadows(useSpotShadows, usePointShadows);
        var origin = playerCamera.transform.position;
        var viewPlanes = useBounce ? GeometryUtility.CalculateFrustumPlanes(playerCamera) : null;
        float viewDistance = playerCamera.farClipPlane;
        float viewDistanceSquared = viewDistance * viewDistance;
        int scanFrame = Time.frameCount;
        var sources = useBounce ? new KeyValuePair<Light, float>[4] : null;
        foreach (var lamp in FindObjectsByType<Light>(FindObjectsSortMode.None))
        {
            if (lamp == flashlightBeam || ownedNaturalLights.Contains(lamp) || System.Array.IndexOf(bounceLights, lamp) >= 0 || System.Array.IndexOf(emitterLights, lamp) >= 0 || ownedIndicators.Contains(lamp) || ownedFurnaceLights.Contains(lamp) || !lamp.isActiveAndEnabled
                || lamp.intensity <= 0f || lamp.GetComponentInParent<PlayerController>() || (lamp.type != LightType.Point && lamp.type != LightType.Spot))
                continue;
            if ((lamp.type == LightType.Point ? usePointShadows : useSpotShadows)
                && lamp.shadows == LightShadows.None && !shadowedLamps.ContainsKey(lamp))
                ApplyWorldShadow(lamp);
            if (lamp.range < 1.5f) continue;

            float original = GetOriginalLampIntensity(lamp);
            if (gain > 1f)
            {
                float applied = original * gain;
                if (!Mathf.Approximately(lamp.intensity, applied)) lamp.intensity = applied;
                adjustedLamps[lamp] = new LampIntensity { Original = original, Applied = applied, ScanFrame = scanFrame };
            }

            if (!useBounce) continue;
            float distance = (lamp.transform.position - origin).sqrMagnitude;
            if (distance > viewDistanceSquared) continue;
            if (!GeometryUtility.TestPlanesAABB(viewPlanes,
                new Bounds(lamp.transform.position, Vector3.one * lamp.range * 2f))) continue;
            float score = distance / Mathf.Clamp(original * Mathf.Sqrt(lamp.range), 0.25f, 8f);
            for (int slot = 0; slot < sources.Length; slot++)
            {
                if (sources[slot].Key && score >= sources[slot].Value) continue;
                for (int copy = sources.Length - 1; copy > slot; copy--)
                    sources[copy] = sources[copy - 1];
                sources[slot] = new KeyValuePair<Light, float>(lamp, score);
                break;
            }
        }

        RestoreUntrackedWorldLamps(scanFrame);
        if (!useBounce)
        {
            SetUnusedLights(0);
            return;
        }

        if (waterVolumesDirty) CacheWaterVolumes();
        int used = 0;
        int flashlightBounces = 0;
        var playerOwner = activePlayer;
        Light worldFlashlight;
        Light viewFlashlight;
        var flashlight = GetFlashlight(playerOwner, out worldFlashlight, out viewFlashlight);
        if (flashlight && useFlashlightShadows)
        {
            PositionFlashlightBeam();
            AddLampBounce(flashlightBeam, flashlightBeam.transform.forward, playerOwner.transform, 0.7f, ref used);
            flashlightBounces = used;
        }
        else if (flashlight)
        {
            AddBounce(playerCamera.transform.position, playerCamera.transform.forward,
                Mathf.Min(flashlight.range, playerCamera.farClipPlane), playerOwner.transform,
                flashlight.color, Mathf.Max(3f, flashlight.intensity * 2.5f), playerCamera.cullingMask, ref used);
            AddLampBounce(flashlight, (playerCamera.transform.forward + playerCamera.transform.right * 0.18f
                - playerCamera.transform.up * 0.1f).normalized, playerOwner.transform, 1.3f, ref used);
            flashlightBounces = used;
        }

        foreach (var source in sources)
        {
            var lamp = source.Key;
            if (!lamp) continue;
            var direction = lamp.type == LightType.Spot ? lamp.transform.forward : Vector3.down;
            int before = used;
            AddLampBounce(lamp, direction, lamp.transform, 1f, ref used);
            if (used == before && lamp.type == LightType.Point)
                AddLampBounce(lamp, (origin - lamp.transform.position).normalized, lamp.transform, 0.85f, ref used);
        }

        SetUnusedLights(used);
        if (logToggleSample)
        {
            logToggleSample = false;
            Logger.LogInfo("World lighting on camera " + playerCamera.name + ": " + adjustedLamps.Count
                + " lamps adjusted, " + minerIndicators.Count + " miner indicators found, " + flashlightBounces + " flashlight bounces, " + glowingLights + " emissive fills, " + used + " total fills.");
        }
    }

    private Light GetFlashlight(PlayerController player, out Light worldLight, out Light viewLight)
    {
        var hat = player.Inventory ? player.Inventory.ActiveTool as ToolMiningHat : null;
        worldLight = FindActiveFlashlight(hat && WorldHatLight != null ? WorldHatLight.GetValue(hat) as GameObject : null);
        if (!worldLight)
            worldLight = FindActiveFlashlight(MiningLight == null ? null : MiningLight.GetValue(player) as GameObject);
        viewLight = FindActiveFlashlight(hat && ViewHatLight != null ? ViewHatLight.GetValue(hat) as GameObject : null);
        return worldLight ? worldLight : viewLight;
    }

    private Light FindActiveFlashlight(GameObject root)
    {
        if (!root || !root.activeInHierarchy) return null;
        var light = root.GetComponentInChildren<Light>();
        return light && (light.isActiveAndEnabled || light == replacedFlashlight) && light.intensity > 0f ? light : null;
    }

    private readonly Dictionary<Renderer, Color> machineStatus = new Dictionary<Renderer, Color>();
    private readonly List<Renderer> removedMachineStatus = new List<Renderer>();

    [HarmonyPatch]
    private static class MachineStatusChanges
    {
        private static readonly Dictionary<System.Reflection.MethodBase, System.Reflection.FieldInfo> Renderers
            = new Dictionary<System.Reflection.MethodBase, System.Reflection.FieldInfo>();

        private static IEnumerable<System.Reflection.MethodBase> TargetMethods()
        {
            var seen = new HashSet<System.Reflection.MethodBase>();
            foreach (string name in new[] { "AutoMiner", "CasingPress", "ChuteHatch", "ConveyorBlockerT2",
                "OreSpawnerMacine", "PipeRoller", "PolishingMachine", "RodExtruder", "RollingMill",
                "RoutingConveyor", "SorterFilterBasket", "ThreadingLathe", "Unpackager", "WireCoiler" })
            {
                var type = AccessTools.TypeByName(name);
                if (type == null) continue;
                var method = AccessTools.DeclaredMethod(type, "ChangeLightMaterial", new[] { typeof(Material) });
                var field = AccessTools.Field(type, "_lightMeshRenderer") ?? AccessTools.Field(type, "_lightRenderer");
                if (method == null || field == null || !seen.Add(method)) continue;
                Renderers[method] = field;
                yield return method;
            }
        }

        private static void Postfix(object __instance, System.Reflection.MethodBase __originalMethod, Material material)
        {
            if (!instance || !material) return;
            var renderer = Renderers[__originalMethod].GetValue(__instance) as Renderer;
            if (!renderer) return;
            var owner = renderer.GetComponentInParent<BuildingObject>();
            if (owner && owner.IsGhost) return;
            Color color;
            if (TryStatusColor(material, Singleton<BuildingManager>.Instance, out color))
                instance.machineStatus[renderer] = color;
            else
                instance.machineStatus[renderer] = Color.black;
        }
    }

    private static bool TryStatusColor(Material material, BuildingManager manager, out Color color)
    {
        color = Color.black;
        var name = material.name.ToLowerInvariant().Replace(" ", "").Replace("_", "").Replace("-", "");
        if ((manager && material == manager.GreenLightMaterial) || name.Contains("greenlight") || name.Contains("lightgreen"))
            color = new Color(0.07f, 1f, 0.14f);
        else if ((manager && material == manager.RedLightMaterial) || name.Contains("redlight") || name.Contains("lightred"))
            color = new Color(1f, 0.035f, 0.025f);
        else if ((manager && material == manager.OrangeLightMaterial) || name.Contains("orangelight") || name.Contains("lightorange"))
            color = new Color(1f, 0.44f, 0.035f);
        return color.maxColorComponent > 0f;
    }

    private static void KeepClosest(List<EmissionSource> sources, EmissionSource source, int capacity)
    {
        int index = sources.FindIndex(existing => source.Distance < existing.Distance);
        if (index < 0) index = sources.Count;
        if (index >= capacity) return;
        sources.Insert(index, source);
        if (sources.Count > capacity) sources.RemoveAt(capacity);
    }

    private static Color EmitterColor(Material material, string rendererName, out bool hot)
    {
        var name = (material.name + " " + rendererName).ToLowerInvariant();
        hot = name.Contains("molten") || name.Contains("lava");
        bool indicator = name.Contains("indicator") || name.Contains("light_green")
            || name.Contains("light_red") || name.Contains("light_orange")
            || name.Contains("greenlight") || name.Contains("redlight") || name.Contains("orangelight")
            || name.Contains("green light") || name.Contains("red light") || name.Contains("orange light")
            || name.Contains("emissive") || name.Contains("glow");
        int emission = material.HasColor(EmissionColor) ? EmissionColor : EmissiveColor;
        var color = material.HasColor(emission) ? material.GetColor(emission) : Color.black;
        if (color.maxColorComponent >= 0.35f) return color;
        if (!hot && !indicator) return Color.black;

        int surface = material.HasColor(BaseColor) ? BaseColor : MainColor;
        color = material.HasColor(surface) ? material.GetColor(surface) : Color.black;
        float max = color.maxColorComponent;
        float min = Mathf.Min(color.r, Mathf.Min(color.g, color.b));
        if (max > 0.1f && max - min > 0.12f) return color / max;
        if (hot) return new Color(1f, 0.31f, 0.07f);
        if (name.Contains("green")) return new Color(0.15f, 1f, 0.2f);
        if (name.Contains("orange") || name.Contains("amber")) return new Color(1f, 0.5f, 0.07f);
        if (name.Contains("red")) return new Color(1f, 0.1f, 0.07f);
        if (name.Contains("blue")) return new Color(0.15f, 0.45f, 1f);
        return Color.black;
    }

    private void AddLampBounce(Light source, Vector3 direction, Transform ignore, float weight, ref int used)
    {
        AddBounce(source.transform.position + direction * 0.04f, direction, Mathf.Min(source.range, playerCamera.farClipPlane),
            ignore, source.color, source.intensity * weight, source.cullingMask, ref used);
    }

    private static bool IsWaterObject(GameObject item)
    {
        if (!item) return false;
        if (item.GetComponentInParent<WaterVolume>()) return true;
        for (var node = item.transform; node; node = node.parent)
        {
            var name = node.name;
            if (name.IndexOf("water", System.StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("river", System.StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
        }
        return item.layer == LayerMask.NameToLayer("Water");
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        waterVolumesDirty = true;
        conveyorProbesDirty = true;
        skylightsDirty = true;
        rendererScan = null;
        nextEmitterScan = 0f;
        nextUpdate = 0f;
    }

    private void OnSceneUnloaded(Scene scene)
    {
        waterVolumesDirty = true;
        ClearConveyorProbeVolumes();
        ClearNaturalLights();
        nextUpdate = 0f;
    }

    [HarmonyPatch]
    private static class ConveyorProbeChanges
    {
        private static IEnumerable<System.Reflection.MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(ConveyorBelt), "OnEnable");
            yield return AccessTools.DeclaredMethod(typeof(ConveyorBelt), "OnDisable");
        }

        private static void Postfix()
        {
            if (instance) instance.conveyorProbesDirty = true;
        }
    }

    private void UpdateConveyorProbes(bool enabled)
    {
        if (!enabled)
        {
            if (conveyorProbeBuildings.Count > 0) RestoreConveyorProbes();
            return;
        }
        if (!conveyorProbesDirty || !LightProbeProxyVolume.isFeatureSupported
            || !GraphicsSettings.HasShaderDefine(BuiltinShaderDefine.UNITY_LIGHT_PROBE_PROXY_VOLUME)) return;
        var probes = LightmapSettings.lightProbes;
        if (!probes || probes.count == 0) return;
        conveyorProbesDirty = false;

        conveyorProbeBuildings.RemoveWhere(building => !building);
        removedConveyorRenderers.Clear();
        foreach (var entry in originalConveyorProbes)
            if (!entry.Key) removedConveyorRenderers.Add(entry.Key);
        foreach (var renderer in removedConveyorRenderers) originalConveyorProbes.Remove(renderer);

        foreach (var belt in ConveyorBelt.AllConveyorBelts)
        {
            if (!belt || !belt.isActiveAndEnabled) continue;
            var building = belt.GetComponentInParent<BuildingObject>();
            if (!building || building.IsGhost || !conveyorProbeBuildings.Add(building)) continue;
            foreach (var renderer in building.GetComponentsInChildren<MeshRenderer>())
            {
                if (!renderer.enabled || renderer.lightProbeUsage != LightProbeUsage.BlendProbes) continue;
                conveyorMaterials.Clear();
                renderer.GetSharedMaterials(conveyorMaterials);
                foreach (var material in conveyorMaterials)
                {
                    if (!material || !material.shader || material.shader.name != "Custom/LitScrollingTexture") continue;
                    var volume = GetConveyorProbeVolume(renderer.bounds.center);
                    originalConveyorProbes.Add(renderer, renderer.lightProbeProxyVolumeOverride);
                    renderer.lightProbeProxyVolumeOverride = volume.gameObject;
                    renderer.lightProbeUsage = LightProbeUsage.UseProxyVolume;
                    break;
                }
            }
        }
    }

    private LightProbeProxyVolume GetConveyorProbeVolume(Vector3 position)
    {
        var cell = Vector3Int.FloorToInt(position / ConveyorProbeChunkSize);
        LightProbeProxyVolume volume;
        if (conveyorProbeVolumes.TryGetValue(cell, out volume) && volume) return volume;

        // Overlap the volumes and align their sample points so belts crossing a volume boundary still match.
        var node = new GameObject("Immersive Lighting - Conveyor Ambient");
        node.transform.SetParent(transform, false);
        node.transform.position = ((Vector3)cell + Vector3.one * 0.5f) * ConveyorProbeChunkSize;
        volume = node.AddComponent<LightProbeProxyVolume>();
        volume.boundingBoxMode = LightProbeProxyVolume.BoundingBoxMode.Custom;
        volume.sizeCustom = Vector3.one * ConveyorProbeGridSize;
        volume.resolutionMode = LightProbeProxyVolume.ResolutionMode.Custom;
        volume.gridResolutionX = ConveyorProbeGridSize;
        volume.gridResolutionY = ConveyorProbeGridSize;
        volume.gridResolutionZ = ConveyorProbeGridSize;
        volume.probePositionMode = LightProbeProxyVolume.ProbePositionMode.CellCenter;
        volume.qualityMode = LightProbeProxyVolume.QualityMode.Low;
        volume.dataFormat = LightProbeProxyVolume.DataFormat.HalfFloat;
        volume.refreshMode = LightProbeProxyVolume.RefreshMode.Automatic;
        conveyorProbeVolumes[cell] = volume;
        return volume;
    }

    private void RestoreConveyorProbes()
    {
        foreach (var entry in originalConveyorProbes)
        {
            if (!entry.Key || entry.Key.lightProbeUsage != LightProbeUsage.UseProxyVolume) continue;
            entry.Key.lightProbeProxyVolumeOverride = entry.Value;
            entry.Key.lightProbeUsage = LightProbeUsage.BlendProbes;
        }
        originalConveyorProbes.Clear();
        conveyorProbeBuildings.Clear();
        conveyorProbesDirty = true;
    }

    private void ClearConveyorProbeVolumes()
    {
        RestoreConveyorProbes();
        foreach (var volume in conveyorProbeVolumes.Values)
            if (volume) Destroy(volume.gameObject);
        conveyorProbeVolumes.Clear();
    }

    private void CacheWaterVolumes()
    {
        waterVolumes.Clear();
        foreach (var water in FindObjectsByType<WaterVolume>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            foreach (var box in water.GetComponents<BoxCollider>())
                if (box.isTrigger) waterVolumes.Add(box);
        waterVolumesDirty = false;
    }

    private bool BounceCrossesWater(Vector3 start, Vector3 impact)
    {
        foreach (var volume in waterVolumes)
        {
            if (!volume || !volume.gameObject.activeInHierarchy) continue;
            var water = volume.transform;
            var box = new Bounds(volume.center, volume.size);
            if (CrossesWaterBox(water.InverseTransformPoint(start), water.InverseTransformPoint(impact), box))
                return true;
        }
        return false;
    }

    private static bool CrossesWaterBox(Vector3 start, Vector3 end, Bounds box)
    {
        // Clip the segment to the oriented trigger in its own coordinates, including rays that start inside it.
        float enter = 0f;
        float exit = 1f;
        var direction = end - start;
        var min = box.min;
        var max = box.max;
        for (int axis = 0; axis < 3; axis++)
        {
            if (Mathf.Abs(direction[axis]) < 0.00001f)
            {
                if (start[axis] < min[axis] || start[axis] > max[axis]) return false;
                continue;
            }

            float near = (min[axis] - start[axis]) / direction[axis];
            float far = (max[axis] - start[axis]) / direction[axis];
            enter = Mathf.Max(enter, Mathf.Min(near, far));
            exit = Mathf.Min(exit, Mathf.Max(near, far));
            if (enter > exit) return false;
        }
        return true;
    }

    private void AddBounce(Vector3 start, Vector3 direction, float range, Transform ignore,
        Color color, float strength, int mask, ref int used)
    {
        if (used >= bounceLights.Length || direction.sqrMagnitude < 0.5f || range <= 0.2f) return;
        CombinedHit hit;
        if (!CombinedPhysics.Raycast(start, direction, out hit, range, Physics.DefaultRaycastLayers, false, ignore)
            || hit.distance < 0.12f) return;
        var hitObject = hit.collider ? hit.collider.gameObject : hit.b3Body ? hit.b3Body.gameObject : null;
        if (IsWaterObject(hitObject) || BounceCrossesWater(start, hit.point)) return;

        var position = hit.point + hit.normal * 0.25f;
        float lightRange = Mathf.Clamp(1.25f + hit.distance * 0.16f, 1.25f, MaxBounceRange);

        // Keep support for other water geometry that uses raycastable shapes instead of a WaterVolume box.
        CombinedHit water;
        if (CombinedPhysics.Raycast(start, direction, out water, hit.distance, Physics.DefaultRaycastLayers,
            true, ignore, IsWaterObject)) return;

        for (int slot = 0; slot < used; slot++)
            if ((bounceLights[slot].transform.position - position).sqrMagnitude < 0.36f) return;

        float facing = Mathf.Clamp01(Vector3.Dot(hit.normal, -direction));
        if (facing < 0.1f) return;
        var fill = GetFillLight(bounceLights, used++);
        fill.transform.position = position;
        fill.color = color;
        fill.cullingMask = mask & ~LayerMask.GetMask("UI", "BuildingGhost", "Player", "ViewModel", "Water");
        fill.range = lightRange;
        fill.intensity = Mathf.Min(0.65f, strength * bounceStrength.Value * facing
            / (1f + hit.distance * hit.distance * 0.08f));
        fill.enabled = true;
    }

    private void UpdateEmitterLights()
    {
        glowingLights = 0;
        if (!lightingEnabled || !bounceEnabled.Value)
            foreach (var fill in ownedFurnaceLights) if (fill && fill.enabled) fill.enabled = false;
        activeIndicators.Clear();
        if (lightingEnabled && playerCamera && playerCamera.isActiveAndEnabled
            && (bounceEnabled.Value || mushroomStrength.Value > 0f || caveGlowStrength.Value > 0f))
            DiscoverEmitters();

        if (lightingEnabled && bounceEnabled.Value && playerCamera && playerCamera.isActiveAndEnabled)
        {
            var origin = playerCamera.transform.position;
            var viewPlanes = GeometryUtility.CalculateFrustumPlanes(playerCamera);
            float viewDistanceSquared = playerCamera.farClipPlane * playerCamera.farClipPlane;

            emissionSources.Clear();
            indicatorSources.Clear();
            foreach (var entry in machineStatus)
            {
                var renderer = entry.Key;
                if (!renderer || !renderer.enabled || !renderer.gameObject.activeInHierarchy
                    || entry.Value.maxColorComponent <= 0f) continue;
                indicatorSources.Add(new EmissionSource
                {
                    Renderer = renderer, Color = entry.Value,
                    Distance = (renderer.bounds.center - origin).sqrMagnitude
                });
            }
            var manager = Singleton<BuildingManager>.Instance;
            foreach (var renderer in knownEmitters)
            {
                if (!renderer || !renderer.enabled || !renderer.gameObject.activeInHierarchy || liquidRenderers.Contains(renderer)
                    || machineStatus.ContainsKey(renderer) || (renderer is MeshRenderer && caveGlowSources.ContainsKey((MeshRenderer)renderer))) continue;
                var bounds = renderer.bounds;
                float distance = (bounds.center - origin).sqrMagnitude;

                Color brightest = Color.black;
                bool hot = false;
                Color statusColor = Color.black;
                emitterMaterials.Clear();
                renderer.GetSharedMaterials(emitterMaterials);
                AutoMiner miner;
                if (minerIndicators.TryGetValue(renderer, out miner) && miner)
                {
                    Color minerColor;
                    if (emitterMaterials.Count <= 1 || !emitterMaterials[1]
                        || !TryStatusColor(emitterMaterials[1], manager, out minerColor))
                        minerColor = miner.Enabled ? new Color(0.07f, 1f, 0.14f) : new Color(1f, 0.035f, 0.025f);
                    indicatorSources.Add(new EmissionSource { Renderer = renderer, Color = minerColor, Distance = distance });
                    continue;
                }
                foreach (var material in emitterMaterials)
                {
                    if (!material) continue;
                    if (TryStatusColor(material, manager, out statusColor)) break;
                    bool materialHot;
                    var color = EmitterColor(material, renderer.name, out materialHot);
                    if (color.maxColorComponent <= brightest.maxColorComponent) continue;
                    brightest = color;
                    hot = materialHot;
                }
                if (statusColor.maxColorComponent > 0f)
                {
                    indicatorSources.Add(new EmissionSource
                    {
                        Renderer = renderer, Color = statusColor, Distance = distance
                    });
                    continue;
                }
                if (distance > viewDistanceSquared || !GeometryUtility.TestPlanesAABB(viewPlanes, bounds)) continue;
                float peak = brightest.maxColorComponent;
                if (peak < 0.35f) continue;
                var source = new EmissionSource { Renderer = renderer, Color = brightest / Mathf.Max(1f, peak),
                    Distance = hot ? Mathf.Max(0f, distance - 16f) : distance, Hot = hot };
                KeepClosest(emissionSources, source, emitterLights.Length);
            }

            foreach (var source in emissionSources)
            {
                var position = source.Renderer.bounds.center;
                var towardPlayer = (origin - position).normalized;
                var fill = GetFillLight(emitterLights, glowingLights++);
                fill.transform.position = position + towardPlayer * 0.15f + Vector3.up * 0.15f;
                fill.cullingMask = playerCamera.cullingMask & ~LayerMask.GetMask("UI", "BuildingGhost", "Player", "ViewModel");
                fill.color = source.Color;
                fill.range = source.Hot ? 4f : 2.5f;
                fill.intensity = source.Hot ? 0.8f : 0.45f;
                fill.enabled = true;
            }
        }
        if (lightingEnabled && bounceEnabled.Value && playerCamera && playerCamera.isActiveAndEnabled
            && indicatorStrength.Value > 0f)
        {
            GeometryUtility.CalculateFrustumPlanes(playerCamera, indicatorViewPlanes);
            bool castShadows = indicatorShadows.Value;
            int pixelBudget = castShadows ? -1 : pixelIndicatorBudget.Value;
            int pixelCount = 0;
            if (pixelBudget >= 0) indicatorSources.Sort(CompareIndicatorDistance);
            int lightMask = EmitterLightMask(castShadows);
            foreach (var source in indicatorSources)
            {
                if (!source.Renderer) continue;
                bool isMiner = minerIndicators.ContainsKey(source.Renderer);
                Vector3 localPosition;
                if (!indicatorLocalPositions.TryGetValue(source.Renderer, out localPosition))
                {
                    var position = StatusPosition(source.Renderer);
                    var building = source.Renderer.GetComponentInParent<BuildingObject>();
                    var outward = building ? position - building.transform.position : source.Renderer.transform.forward;
                    outward.y = 0f;
                    if (outward.sqrMagnitude < 0.01f) outward = source.Renderer.transform.forward;
                    position += outward.normalized * (isMiner ? 0.48f : 0.24f)
                        + Vector3.up * (isMiner ? 0.22f : 0.12f);
                    localPosition = source.Renderer.transform.InverseTransformPoint(position);
                    indicatorLocalPositions[source.Renderer] = localPosition;
                }

                var lightPosition = source.Renderer.transform.TransformPoint(localPosition);
                float reach = isMiner ? 4.5f : 3.5f;
                // Cull the illumination volume, never the small indicator mesh itself.
                var affectedBounds = new Bounds(lightPosition, Vector3.one * (reach * 2f + 1f));
                if (!GeometryUtility.TestPlanesAABB(indicatorViewPlanes, affectedBounds)) continue;
                Light fill;
                if (!indicatorLights.TryGetValue(source.Renderer, out fill) || !fill)
                {
                    fill = CreateFillLight();
                    indicatorLights[source.Renderer] = fill;
                    ownedIndicators.Add(fill);
                }
                if (fill.transform.position != lightPosition) fill.transform.position = lightPosition;
                if (fill.cullingMask != lightMask) fill.cullingMask = lightMask;
                if (fill.color != source.Color) fill.color = source.Color;
                if (fill.range != reach) fill.range = reach;
                var mode = pixelBudget < 0 || pixelCount++ < pixelBudget
                    ? LightRenderMode.ForcePixel
                    : LightRenderMode.ForceVertex;
                if (fill.renderMode != mode) fill.renderMode = mode;
                ConfigureEmitterShadows(fill, castShadows);
                activeIndicators.Add(fill);
                float strength = indicatorStrength.Value * (isMiner ? 1.5f : 1f);
                if (fill.intensity != strength) fill.intensity = strength;
                if (!fill.enabled) fill.enabled = true;
            }
        }

        foreach (var light in ownedIndicators)
            if (light && light.enabled && !activeIndicators.Contains(light)) light.enabled = false;
        for (int i = glowingLights; i < emitterLights.Length; i++)
            if (emitterLights[i]) emitterLights[i].enabled = false;
    }

    private static int EmitterLightMask(bool castShadows)
    {
        return castShadows
            ? ~LayerMask.GetMask("UI", "BuildingGhost", "ViewModel")
            : playerCamera.cullingMask & ~LayerMask.GetMask("UI", "BuildingGhost", "Player", "ViewModel");
    }

    private bool UpdateNaturalLights(bool enabled)
    {
        bool active = false;
        float mushrooms = enabled ? mushroomStrength.Value : 0f;
        float caveGlow = enabled ? caveGlowStrength.Value : 0f;
        if (mushrooms > 0f || caveGlow > 0f) GeometryUtility.CalculateFrustumPlanes(playerCamera, caveGlowViewPlanes);
        foreach (var entry in caveGlowSources)
        {
            var renderer = entry.Key;
            var source = entry.Value;
            var fill = source.Fill;
            bool mushroom = source.Kind == CaveGlowKind.Mushroom;
            bool berry = source.Kind == CaveGlowKind.Berry;
            float strength = mushroom ? mushrooms : caveGlow;
            if (strength > 0f && renderer && renderer.enabled && renderer.gameObject.activeInHierarchy)
            {
                var bounds = renderer.bounds;
                float size = bounds.extents.magnitude;
                float reach;
                Vector3 position;
                if (mushroom)
                {
                    reach = Mathf.Clamp(1.1f + size * 4.2f, 1.4f, 3.1f);
                    position = bounds.center + Vector3.up * (bounds.extents.y + 0.04f);
                    strength *= Mathf.Clamp(size / 0.32f, 0.22f, 1f);
                }
                else if (berry)
                {
                    reach = Mathf.Clamp(2.6f + size * 1.45f, 3.6f, 5.6f);
                    position = bounds.center - Vector3.up * Mathf.Min(bounds.extents.y * 0.2f, 0.3f);
                    strength *= 3f;
                }
                else
                {
                    reach = Mathf.Clamp(1.25f + size * 1.45f, 2f, 3.2f);
                    position = bounds.center + Vector3.up * (bounds.extents.y + 0.08f);
                    strength *= 0.7f;
                }
                bool needsBerrySample = berry && (!fill || fill.transform.position != position);
                float visibleReach = needsBerrySample ? reach * BerryMaxRangeScale : berry ? fill.range : reach;
                if (GeometryUtility.TestPlanesAABB(caveGlowViewPlanes, new Bounds(position, Vector3.one * (2f * visibleReach + 0.75f))))
                {
                    if (!fill)
                    {
                        source.Fill = fill = CreateFillLight();
                        fill.name = "Immersive Lighting - " + source.Kind + " Glow";
                        fill.cullingMask = EmitterLightMask(true);
                        fill.color = source.Color;
                        ConfigureEmitterShadows(fill, true);
                        if (berry) fill.shadows = LightShadows.Soft;
                        fill.shadowCustomResolution = 128;
                        fill.shadowNearPlane = 0.05f;
                        ownedNaturalLights.Add(fill);
                    }
                    if (berry) reach = needsBerrySample ? FindBerryLightRange(position, reach) : fill.range;
                    if (fill.transform.position != position) fill.transform.position = position;
                    if (fill.range != reach) fill.range = reach;
                    if (fill.intensity != strength) fill.intensity = strength;
                    if (!fill.enabled) fill.enabled = true;
                    active = true;
                    continue;
                }
            }
            if (fill && fill.enabled) fill.enabled = false;
        }

        bool useSkylights = enabled && skylightStrength.Value > 0f;
        if (useSkylights && skylightsDirty) DiscoverSkylights();
        foreach (var entry in skylights)
        {
            var original = entry.Key;
            var beam = entry.Value;
            if (!beam) continue;
            bool on = useSkylights && original && original.isActiveAndEnabled && original.intensity > 0f;
            if (beam.enabled != on) beam.enabled = on;
            if (!on) continue;
            float power = GetOriginalLampIntensity(original);
            // Short baked shafts use strong source intensities to compensate for their lightmap falloff.
            if (original.range < 55f) power = Mathf.Min(power, 2f);
            float depth = Mathf.InverseLerp(23f, 49f, beam.range);
            float intensity = power * skylightStrength.Value * Mathf.SmoothStep(SkylightIntensityScale, DeepSkylightIntensityScale, depth);
            if (beam.intensity != intensity) beam.intensity = intensity;
            active = true;
        }
        return active;
    }

    private static float FindBerryLightRange(Vector3 position, float nominalReach)
    {
        const int rayCount = 18;
        const float goldenAngle = 2.3999632f;
        float farthest = 0f;
        CombinedHit hit;
        if (CastCaveLightRay(position, Vector3.down, nominalReach, out hit)) farthest = hit.distance;

        // Sample all around the vine. A close ceiling on one ray should not shorten the glow below it.
        for (int index = 0; index < rayCount; index++)
        {
            float y = 1f - 2f * (index + 0.5f) / rayCount;
            float radius = Mathf.Sqrt(1f - y * y);
            float angle = index * goldenAngle;
            var direction = new Vector3(radius * Mathf.Cos(angle), y, radius * Mathf.Sin(angle));
            if (CastCaveLightRay(position, direction, nominalReach, out hit))
                farthest = Mathf.Max(farthest, hit.distance);
        }

        return Mathf.Clamp(farthest * 1.25f, nominalReach, nominalReach * BerryMaxRangeScale);
    }

    private void DiscoverSkylights()
    {
        skylightsDirty = false;
        foreach (var source in FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            var baking = source.bakingOutput;
            // All downward-facing baked spots in the installed cave scenes are daylight shafts.
            if (source.type != LightType.Spot || !baking.isBaked || baking.lightmapBakeType != LightmapBakeType.Baked
                || source.transform.forward.y > -0.8f || skylights.ContainsKey(source)) continue;
            var node = new GameObject("Immersive Lighting - Cave Skylight");
            node.transform.SetParent(source.transform, false);
            var beam = node.AddComponent<Light>();
            beam.enabled = false;
            beam.type = LightType.Spot;
            beam.renderMode = LightRenderMode.ForcePixel;
            beam.color = source.color;
            beam.useColorTemperature = source.useColorTemperature;
            beam.colorTemperature = source.colorTemperature;
            beam.cullingMask = source.cullingMask & EmitterLightMask(true);
            beam.cookie = source.cookie;
            AimSkylightBeam(source, beam);
            beam.shadows = LightShadows.Soft;
            bool deepBeam = beam.range >= 35f;
            beam.shadowCustomResolution = deepBeam ? 1024 : 512;
            beam.shadowStrength = 1f;
            beam.shadowBias = deepBeam ? 0.015f : 0.03f;
            beam.shadowNormalBias = deepBeam ? 0.05f : 0.10f;
            beam.useViewFrustumForShadowCasterCull = false;
            skylights.Add(source, beam);
            ownedNaturalLights.Add(beam);
        }
    }

    private static void AimSkylightBeam(Light source, Light beam)
    {
        var position = source.transform.position;
        var direction = source.transform.forward;
        CombinedHit center;
        bool hasCenter = CastCaveLightRay(position, direction, source.range, out center) && center.distance >= 4f;
        float landingDistance = hasCenter ? center.distance : 0f;
        if (!hasCenter || !IsSkylightLanding(center))
        {
            Vector3 floorDirection;
            float floorDistance;
            if (FindSkylightFloor(source, out floorDirection, out floorDistance))
            {
                direction = floorDirection;
                landingDistance = floorDistance;
            }
        }

        // Follow an unobstructed ray into the opening. This keeps the real-time shadow close enough to resolve.
        const float heightAboveFloor = 11f;
        float advance = Mathf.Max(0f, landingDistance - heightAboveFloor);
        var beamOrigin = position + direction * advance;
        if (landingDistance > 0f)
        {
            var landing = position + direction * landingDistance;
            beamOrigin = OffsetSkylightOrigin(source, beamOrigin, landing);
            direction = (landing - beamOrigin).normalized;
        }
        beam.transform.SetPositionAndRotation(beamOrigin, Quaternion.LookRotation(direction, source.transform.up));
        beam.spotAngle = Mathf.Min(source.spotAngle, source.range <= 55f ? 78f : 64f);
        beam.range = FindSkylightRange(beam, source.range);
    }

    private static float FindSkylightRange(Light beam, float authoredRange)
    {
        var origin = beam.transform;
        float coneRadius = Mathf.Tan(beam.spotAngle * Mathf.Deg2Rad * 0.5f);
        const int rings = 5;
        const int raysPerRing = 24;
        float farthest = 0f;
        CombinedHit hit;
        if (CastCaveLightRay(origin.position, origin.forward, authoredRange, out hit)) farthest = hit.distance;

        // Each ray stops at an occluder. Other rays can pass it and reach the floor below.
        for (int ring = 1; ring <= rings; ring++)
        for (int side = 0; side < raysPerRing; side++)
        {
            float angle = (side + (ring % 2) * 0.5f) * (2f * Mathf.PI / raysPerRing);
            var offset = origin.right * Mathf.Cos(angle) + origin.up * Mathf.Sin(angle);
            var direction = origin.forward + offset * (coneRadius * ring / rings);
            if (CastCaveLightRay(origin.position, direction, authoredRange, out hit))
                farthest = Mathf.Max(farthest, hit.distance);
        }
        // Short shafts can reach their floor near the end of the authored cone. Leave room for
        // direct light to fall off past that surface without searching outside the original range.
        float maximum = authoredRange < 55f ? authoredRange * 1.35f : authoredRange;
        return farthest > 0f ? Mathf.Min(maximum, farthest * 1.65f) : authoredRange;
    }

    private static Vector3 OffsetSkylightOrigin(Light source, Vector3 beamOrigin, Vector3 landing)
    {
        var opening = source.transform;
        var right = Vector3.ProjectOnPlane(opening.right, Vector3.up).normalized;
        var cross = Vector3.Cross(right, Vector3.up);
        float offsetDistance = Mathf.Min(4.5f, Mathf.Max(0f, beamOrigin.y - landing.y) * 0.42f);
        float openingCone = Mathf.Cos(source.spotAngle * Mathf.Deg2Rad * 0.5f);
        if (offsetDistance < 0.3f) return beamOrigin;

        // Leave a slight angle to the daylight so the miner's shadow extends past their feet in first person.
        for (int step = 2; step >= 1; step--)
        for (int side = 0; side < 8; side++)
        {
            float angle = (side + 0.5f) * Mathf.PI * 0.25f;
            var offset = right * Mathf.Cos(angle) + cross * Mathf.Sin(angle);
            var candidate = beamOrigin + offset * (offsetDistance * step * 0.5f);
            var shaft = candidate - opening.position;
            if (Vector3.Dot(shaft.normalized, opening.forward) < openingCone) continue;
            if (!ClearSkylightPath(opening.position, candidate, 0.05f)) continue;
            if (ClearSkylightPath(candidate, landing, 0.2f)) return candidate;
        }
        return beamOrigin;
    }

    private static bool ClearSkylightPath(Vector3 start, Vector3 end, float endpointPadding)
    {
        var span = end - start;
        float distance = span.magnitude - endpointPadding;
        CombinedHit hit;
        return distance <= 0f || !CastCaveLightRay(start, span, distance, out hit);
    }

    private static bool FindSkylightFloor(Light source, out Vector3 direction, out float distance)
    {
        var origin = source.transform;
        float spread = Mathf.Min(0.36f, Mathf.Tan(source.spotAngle * Mathf.Deg2Rad * 0.5f) * 0.65f);
        for (int ring = 1; ring <= 2; ring++)
        for (int side = 0; side < 8; side++)
        {
            float angle = side * (Mathf.PI * 0.25f);
            var offset = origin.right * Mathf.Cos(angle) + origin.up * Mathf.Sin(angle);
            var ray = (origin.forward + offset * (spread * 0.5f * ring)).normalized;
            CombinedHit hit;
            if (!CastCaveLightRay(origin.position, ray, source.range, out hit) || !IsSkylightLanding(hit)) continue;
            direction = ray;
            distance = hit.distance;
            return true;
        }
        direction = origin.forward;
        distance = 0f;
        return false;
    }

    private static bool IsSkylightLanding(CombinedHit hit)
    {
        return hit.distance >= 4f && hit.normal.y >= 0.35f;
    }

    private static bool CastCaveLightRay(Vector3 start, Vector3 direction, float range, out CombinedHit hit)
    {
        return CombinedPhysics.Raycast(start, direction, out hit, range, Physics.DefaultRaycastLayers,
            false, null, IsCaveLightOccluder);
    }

    private static bool IsCaveLightOccluder(GameObject item)
    {
        // RoofCollider caps the playable area for physics but has no visible surface to cast a shadow.
        return item && item.name.IndexOf("RoofCollider", System.StringComparison.OrdinalIgnoreCase) < 0;
    }

    private void ClearNaturalLights()
    {
        foreach (var light in ownedNaturalLights)
        {
            if (!light) continue;
            light.enabled = false;
            Destroy(light.gameObject);
        }
        ownedNaturalLights.Clear();
        caveGlowSources.Clear();
        caveGlowColors.Clear();
        skylights.Clear();
        skylightsDirty = true;
        rendererScan = null;
        nextEmitterScan = 0f;
    }

    private static void ConfigureEmitterShadows(Light fill, bool enabled)
    {
        var shadows = enabled ? LightShadows.Hard : LightShadows.None;
        if (fill.shadows == shadows) return;
        if (enabled)
        {
            fill.shadowCustomResolution = EmitterShadowResolution;
            fill.shadowStrength = 1f;
            fill.shadowBias = 0.025f;
            fill.shadowNormalBias = 0.1f;
            fill.useViewFrustumForShadowCasterCull = false;
        }
        fill.shadows = shadows;
    }

    private static int CompareIndicatorDistance(EmissionSource first, EmissionSource second)
    {
        int order = first.Distance.CompareTo(second.Distance);
        return order != 0 ? order : first.Renderer.GetInstanceID().CompareTo(second.Renderer.GetInstanceID());
    }

    private Vector3 StatusPosition(Renderer renderer)
    {
        var filter = renderer.GetComponent<MeshFilter>();
        var skinned = renderer as SkinnedMeshRenderer;
        var mesh = filter ? filter.sharedMesh : skinned ? skinned.sharedMesh : null;
        if (!mesh) return renderer.bounds.center;
        emitterMaterials.Clear();
        renderer.GetSharedMaterials(emitterMaterials);
        var manager = Singleton<BuildingManager>.Instance;
        bool isMiner = minerIndicators.ContainsKey(renderer);
        for (int i = 0; i < emitterMaterials.Count && i < mesh.subMeshCount; i++)
        {
            Color color;
            if (isMiner ? i != 1 : !emitterMaterials[i] || !TryStatusColor(emitterMaterials[i], manager, out color)) continue;
            var bounds = mesh.GetSubMesh(i).bounds;
            if (bounds.size.sqrMagnitude > 0.00001f)
                return renderer.transform.TransformPoint(bounds.center);
        }
        return renderer.bounds.center;
    }

    private void SetFurnacePour(Component furnace, Transform plane, bool processing)
    {
        if (!plane) return;
        FurnaceFrame frame;
        if (!furnaceFrames.TryGetValue(plane, out frame))
        {
            frame = new FurnaceFrame();
            furnaceFrames.Add(plane, frame);
            var building = furnace.GetComponentInParent<BuildingObject>();
            var root = building ? building.transform : furnace.transform;
            bool casting = furnace is CastingFurnace;
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer.transform.IsChildOf(plane)) continue;
                var material = renderer.sharedMaterial;
                var name = (renderer.name + " " + (material ? material.name : "")).ToLowerInvariant();
                if (!name.Contains("molten") && !name.Contains("liquid")
                    && !name.Contains("pour") && !name.Contains("lava")) continue;
                frame.AnimatedLiquid.Add(renderer);
                liquidRenderers.Add(renderer);
                if (!casting || !material || !material.name.StartsWith("MoltenMetal", System.StringComparison.Ordinal)) continue;
                var meshFilter = renderer.GetComponent<MeshFilter>();
                var mesh = meshFilter ? meshFilter.sharedMesh : null;
                if (!mesh) continue;
                if (mesh.name == "Plane" || mesh.name == "CastingFurnace_Metal")
                    frame.CastingSurfaces.Add(new CastingSurface { Renderer = renderer, IsPool = mesh.name == "Plane" });
            }
            if (!frame.CastingSurfaces.Exists(surface => surface.IsPool)) frame.CastingSurfaces.Clear();
        }
        frame.Processing = processing;
        if (!processing) DisableFurnaceGlow(plane, frame);
    }

    private void LateUpdate()
    {
        UpdateFlashlightBeam();
        UpdateHeldLanternShadows();
        UpdatePlayerShadow();
        foreach (var entry in furnaceFrames)
            if (entry.Key) UpdateFurnaceGlow(entry.Key, entry.Value);
    }

    private void UpdateFurnaceGlow(Transform plane, FurnaceFrame frame)
    {
        if (!plane) return;
        Renderer renderer;
        if (!liveLiquids.TryGetValue(plane, out renderer))
        {
            renderer = plane.GetComponentInChildren<Renderer>(true);
            liveLiquids.Add(plane, renderer);
            if (renderer) liquidRenderers.Add(renderer);
        }

        bool enabled = lightingEnabled && bounceEnabled.Value && playerCamera
            && plane.gameObject.activeInHierarchy && frame.Processing;
        if (!enabled)
        {
            DisableFurnaceGlow(plane, frame);
            return;
        }

        if (frame.CastingSurfaces.Count > 0)
        {
            UpdateCastingSurfaces(frame);
            return;
        }

        Light fill;
        furnaceLights.TryGetValue(plane, out fill);
        Renderer animated = null;
        foreach (var candidate in frame.AnimatedLiquid)
        {
            if (!candidate || !candidate.enabled || !candidate.gameObject.activeInHierarchy) continue;
            animated = candidate;
            break;
        }
        if (!fill)
        {
            fill = CreateFillLight();
            furnaceLights[plane] = fill;
            ownedFurnaceLights.Add(fill);
            fill.range = 4f;
        }

        if (animated) renderer = animated;
        var liquidPosition = animated ? animated.bounds.center : plane.position;
        fill.transform.position = liquidPosition + Vector3.up * 0.75f;
        bool castShadows = furnaceShadows.Value;
        fill.cullingMask = EmitterLightMask(castShadows);
        ConfigureEmitterShadows(fill, castShadows);
        fill.color = FurnaceGlowColor(renderer);
        fill.intensity = 1.6f;
        fill.enabled = true;
    }

    private void UpdateCastingSurfaces(FurnaceFrame frame)
    {
        bool troughLit = false;
        bool castShadows = furnaceShadows.Value;
        foreach (var surface in frame.CastingSurfaces)
        {
            var renderer = surface.Renderer;
            var fill = surface.Light;
            if (!renderer || !renderer.enabled || !renderer.gameObject.activeInHierarchy || (!surface.IsPool && troughLit))
            {
                if (fill && fill.enabled) fill.enabled = false;
                continue;
            }

            if (!surface.IsPool) troughLit = true;
            if (!fill)
            {
                surface.Light = fill = CreateFillLight();
                ownedFurnaceLights.Add(fill);
                fill.name = surface.IsPool ? "Immersive Lighting - Casting Pool" : "Immersive Lighting - Pour Trough";
                fill.range = surface.IsPool ? 3.8f : 2.6f;
                fill.intensity = surface.IsPool ? 1.25f : 0.75f;
                fill.shadowNearPlane = 0.055f;
            }

            var bounds = renderer.bounds;
            float height = surface.IsPool ? 0.42f : bounds.extents.y + 0.13f;
            var position = bounds.center + Vector3.up * height;
            if (fill.transform.position != position) fill.transform.position = position;
            var mask = EmitterLightMask(castShadows);
            if (fill.cullingMask != mask) fill.cullingMask = mask;
            ConfigureEmitterShadows(fill, castShadows);
            if (castShadows && fill.shadowCustomResolution != 128) fill.shadowCustomResolution = 128;
            var color = FurnaceGlowColor(renderer);
            if (fill.color != color) fill.color = color;
            if (!fill.enabled) fill.enabled = true;
        }
    }

    private static Color FurnaceGlowColor(Renderer renderer)
    {
        if (renderer)
        {
            var material = renderer.sharedMaterial;
            if (material)
            {
                bool hot;
                var sampled = EmitterColor(material, renderer.name, out hot);
                if (sampled.maxColorComponent >= 0.35f) return sampled / Mathf.Max(1f, sampled.maxColorComponent);
            }
        }
        return new Color(1f, 0.31f, 0.07f);
    }

    private void DisableFurnaceGlow(Transform plane, FurnaceFrame frame)
    {
        Light fill;
        if (furnaceLights.TryGetValue(plane, out fill) && fill && fill.enabled) fill.enabled = false;
        foreach (var surface in frame.CastingSurfaces)
            if (surface.Light && surface.Light.enabled) surface.Light.enabled = false;
    }

    private static IEnumerator TrackPour(Component furnace, Transform plane, IEnumerator original)
    {
        try
        {
            if (original.MoveNext())
            {
                if (instance) instance.SetFurnacePour(furnace, plane, true);
                yield return original.Current;
                while (original.MoveNext()) yield return original.Current;
            }
        }
        finally
        {
            if (instance) instance.SetFurnacePour(furnace, plane, false);
            var disposable = original as System.IDisposable;
            if (disposable != null) disposable.Dispose();
        }
    }

    [HarmonyPatch(typeof(CastingFurnace), "ProcessOre")]
    private static class CastingPourStart
    {
        private static void Postfix(CastingFurnace __instance, ref IEnumerator __result)
        {
            __result = TrackPour(__instance, __instance.LiquidPlane, __result);
        }
    }

    [HarmonyPatch(typeof(BlastFurnace), "ProcessOre")]
    private static class BlastPourStart
    {
        private static void Postfix(BlastFurnace __instance, ref IEnumerator __result)
        {
            __result = TrackPour(__instance, __instance.LiquidPlane, __result);
        }
    }

    [HarmonyPatch(typeof(CastingFurnace), "CreateOutputOrePiece")]
    private static class CastingPourEnd
    {
        private static void Postfix(CastingFurnace __instance)
        {
            if (instance) instance.SetFurnacePour(__instance, __instance.LiquidPlane, false);
        }
    }

    [HarmonyPatch(typeof(BlastFurnace), "CreateOutputOrePiece")]
    private static class BlastPourEnd
    {
        private static void Postfix(BlastFurnace __instance)
        {
            if (instance) instance.SetFurnacePour(__instance, __instance.LiquidPlane, false);
        }
    }

    private void DiscoverEmitters()
    {
        if (rendererScan == null)
        {
            if (Time.unscaledTime < nextEmitterScan) return;
            rendererScan = FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            rendererScanIndex = 0;
            nextEmitters.Clear();
            removedMachineStatus.Clear();
            foreach (var entry in machineStatus)
                if (!entry.Key) removedMachineStatus.Add(entry.Key);
            foreach (var renderer in removedMachineStatus) machineStatus.Remove(renderer);
            discoveredEmitters.Clear();
            removedLiquids.Clear();
            foreach (var entry in liveLiquids)
            {
                if (!entry.Key) removedLiquids.Add(entry.Key);
                FurnaceFrame frame;
                if ((!entry.Key || !entry.Key.gameObject.activeInHierarchy)
                    && furnaceFrames.TryGetValue(entry.Key, out frame))
                    DisableFurnaceGlow(entry.Key, frame);
            }
            foreach (var plane in removedLiquids)
            {
                liquidRenderers.Remove(liveLiquids[plane]);
                liveLiquids.Remove(plane);
                FurnaceFrame frame;
                if (furnaceFrames.TryGetValue(plane, out frame))
                {
                    foreach (var renderer in frame.AnimatedLiquid) liquidRenderers.Remove(renderer);
                    foreach (var surface in frame.CastingSurfaces)
                    {
                        var light = surface.Light;
                        if (!light) continue;
                        ownedFurnaceLights.Remove(light);
                        Destroy(light.gameObject);
                    }
                    furnaceFrames.Remove(plane);
                }
                Light fill;
                if (!furnaceLights.TryGetValue(plane, out fill)) continue;
                furnaceLights.Remove(plane);
                ownedFurnaceLights.Remove(fill);
                if (fill) Destroy(fill.gameObject);
            }

            staleIndicators.Clear();
            foreach (var entry in indicatorLights)
            {
                if (entry.Key) continue;
                staleIndicators.Add(entry.Key);
                ownedIndicators.Remove(entry.Value);
                if (entry.Value) Destroy(entry.Value.gameObject);
            }
            foreach (var stale in staleIndicators)
            {
                indicatorLights.Remove(stale);
                indicatorLocalPositions.Remove(stale);
            }

            removedCaveGlowSources.Clear();
            foreach (var entry in caveGlowSources)
            {
                if (entry.Key) continue;
                removedCaveGlowSources.Add(entry.Key);
                var fill = entry.Value.Fill;
                if (!fill) continue;
                fill.enabled = false;
                ownedNaturalLights.Remove(fill);
                Destroy(fill.gameObject);
            }
            foreach (var stale in removedCaveGlowSources) caveGlowSources.Remove(stale);

            minerIndicators.Clear();
            foreach (var miner in FindObjectsByType<AutoMiner>(FindObjectsSortMode.None))
            {
                var owner = miner.GetComponentInParent<BuildingObject>();
                if (owner && owner.IsGhost) continue;
                var renderer = MinerIndicator == null ? null : MinerIndicator.GetValue(miner) as Renderer;
                if (!renderer || !discoveredEmitters.Add(renderer)) continue;
                minerIndicators.Add(renderer, miner);
                nextEmitters.Add(renderer);
            }
        }

        var manager = Singleton<BuildingManager>.Instance;
        int end = Mathf.Min(rendererScanIndex + 96, rendererScan.Length);
        for (; rendererScanIndex < end; rendererScanIndex++)
        {
            var renderer = rendererScan[rendererScanIndex];
            if (!renderer || !renderer.gameObject.activeInHierarchy || discoveredEmitters.Contains(renderer) || liquidRenderers.Contains(renderer) || machineStatus.ContainsKey(renderer)) continue;

            emitterMaterials.Clear();
            renderer.GetSharedMaterials(emitterMaterials);
            if (caveGlowSources.ContainsKey(renderer) || RegisterCaveGlow(renderer)) continue;
            bool emits = false;
            foreach (var material in emitterMaterials)
            {
                if (!material) continue;
                Color status;
                bool hot;
                if (TryStatusColor(material, manager, out status)
                    || EmitterColor(material, renderer.name, out hot).maxColorComponent >= 0.35f)
                {
                    emits = true;
                    break;
                }
            }
            if (!emits || renderer.GetComponentInParent<PlayerController>() || IsWaterObject(renderer.gameObject)) continue;
            var building = renderer.GetComponentInParent<BuildingObject>();
            if (building && building.IsGhost) continue;
            discoveredEmitters.Add(renderer);
            nextEmitters.Add(renderer);
        }
        if (rendererScanIndex < rendererScan.Length) return;

        knownEmitters.Clear();
        knownEmitters.AddRange(nextEmitters);
        rendererScan = null;
        nextEmitterScan = Time.unscaledTime + 0.5f;
    }

    private bool RegisterCaveGlow(MeshRenderer renderer)
    {
        foreach (var material in emitterMaterials)
        {
            if (!material || !material.HasColor(EmissionColor)
                || material.GetColor(EmissionColor).maxColorComponent < 0.35f) continue;
            var name = material.name;
            var comparison = System.StringComparison.OrdinalIgnoreCase;
            CaveGlowKind kind;
            if (name.StartsWith("Mushroom", comparison) || name.StartsWith("Glowingshrooms", comparison))
                kind = CaveGlowKind.Mushroom;
            else if (name.StartsWith("Berries", comparison))
                kind = CaveGlowKind.Berry;
            else if (name.StartsWith("NewDiamondOre", comparison))
                kind = CaveGlowKind.Diamond;
            else
                continue;

            Color color;
            if (!caveGlowColors.TryGetValue(material, out color))
            {
                color = SampleCaveGlowColor(material, kind == CaveGlowKind.Mushroom);
                caveGlowColors.Add(material, color);
            }
            caveGlowSources.Add(renderer, new CaveGlowSource { Kind = kind, Color = color });
            return true;
        }
        return false;
    }

    private static Color SampleCaveGlowColor(Material material, bool useAlbedoFallback)
    {
        var tint = material.GetColor(EmissionColor);
        var texture = material.HasProperty("_EmissionMap") ? material.GetTexture("_EmissionMap") : null;
        if (!texture && useAlbedoFallback) texture = material.mainTexture;
        if (texture)
        {
            var sample = new Texture2D(32, 32, TextureFormat.RGBA32, false, true);
            try
            {
                var sum = Color.black;
                foreach (var pixel in ReadTexturePixels(texture, sample))
                {
                    var color = (Color)pixel;
                    float brightness = color.maxColorComponent;
                    sum += color * (brightness * brightness * color.a);
                }
                if (sum.maxColorComponent > 0f) tint *= (sum / sum.maxColorComponent).gamma;
            }
            finally { Destroy(sample); }
        }
        if (tint.maxColorComponent <= 0f) return new Color(1f, 0.74f, 0.35f);
        var normalized = tint / tint.maxColorComponent;
        normalized.a = 1f;
        return normalized;
    }

    private struct LampIntensity
    {
        public float Original;
        public float Applied;
        public int ScanFrame;
    }

    private readonly Dictionary<Light, LampIntensity> adjustedLamps = new Dictionary<Light, LampIntensity>();
    private readonly List<Light> untrackedWorldLamps = new List<Light>();
    private ConfigEntry<float> lampGain;
    private float noticeUntil;

    private float GetOriginalLampIntensity(Light lamp)
    {
        float current = lamp.intensity;
        LampIntensity adjusted;
        return adjustedLamps.TryGetValue(lamp, out adjusted) && Mathf.Approximately(current, adjusted.Applied)
            ? adjusted.Original : current;
    }

    private void RestoreUntrackedWorldLamps(int scanFrame)
    {
        foreach (var entry in adjustedLamps)
        {
            if (entry.Value.ScanFrame == scanFrame) continue;
            RestoreWorldLamp(entry.Key, entry.Value);
            untrackedWorldLamps.Add(entry.Key);
        }
        foreach (var lamp in untrackedWorldLamps) adjustedLamps.Remove(lamp);
        untrackedWorldLamps.Clear();
    }

    private void RestoreWorldLamps()
    {
        foreach (var entry in adjustedLamps)
            RestoreWorldLamp(entry.Key, entry.Value);
        adjustedLamps.Clear();
    }

    private static void RestoreWorldLamp(Light lamp, LampIntensity adjusted)
    {
        if (lamp && Mathf.Approximately(lamp.intensity, adjusted.Applied))
            lamp.intensity = adjusted.Original;
    }

    private void ShowToggleNotice()
    {
        if (!toggleCanvas)
        {
            var root = new GameObject("Immersive Lighting status", typeof(Canvas), typeof(CanvasScaler));
            root.transform.SetParent(transform, false);
            toggleCanvas = root.GetComponent<Canvas>();
            toggleCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            toggleCanvas.sortingOrder = 32000;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);

            var panel = new GameObject("Status background", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            panel.transform.SetParent(root.transform, false);
            var panelRect = (RectTransform)panel.transform;
            panelRect.anchorMin = panelRect.anchorMax = new Vector2(0.5f, 1f);
            panelRect.pivot = new Vector2(0.5f, 1f);
            panelRect.anchoredPosition = new Vector2(0f, -26f);
            panelRect.sizeDelta = new Vector2(330f, 46f);
            var image = panel.GetComponent<Image>();
            image.color = new Color(0.06f, 0.08f, 0.1f, 0.92f);
            image.raycastTarget = false;

            var label = new GameObject("Status label", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            label.transform.SetParent(panel.transform, false);
            var labelRect = (RectTransform)label.transform;
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = labelRect.offsetMax = Vector2.zero;
            toggleLabel = label.GetComponent<Text>();
            toggleLabel.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            toggleLabel.fontSize = 22;
            toggleLabel.alignment = TextAnchor.MiddleCenter;
            toggleLabel.raycastTarget = false;
        }

        toggleLabel.text = lightingEnabled ? "Immersive Lighting  ON" : "Immersive Lighting  OFF";
        toggleLabel.color = lightingEnabled ? new Color(0.66f, 1f, 0.78f) : Color.white;
        toggleCanvas.enabled = true;
        noticeUntil = Time.unscaledTime + 2.5f;
    }

    private void UpdateFlashlightBeam()
    {
        Light worldLight = null;
        Light viewLight = null;
        var source = lightingEnabled && replaceFlashlight.Value && playerCamera
            && playerCamera.isActiveAndEnabled && activePlayer && activePlayer.isActiveAndEnabled
            ? GetFlashlight(activePlayer, out worldLight, out viewLight) : null;
        if (!source)
        {
            if (flashlightBeam) flashlightBeam.enabled = false;
            SetReplacedFlashlight(null);
            RestrictViewFlashlight(null);
            return;
        }

        if (!flashlightBeam) CreateFlashlightBeam();
        SetReplacedFlashlight(worldLight);
        RestrictViewFlashlight(viewLight);
        flashlightBeam.color = source.color;
        flashlightBeam.intensity = source.intensity;
        flashlightBeam.range = source.range;
        flashlightBeam.spotAngle = source.type == LightType.Spot ? source.spotAngle : 52f;
        flashlightBeam.useColorTemperature = source.useColorTemperature;
        flashlightBeam.colorTemperature = source.colorTemperature;
        UpdateFlashlightCookie(source.type == LightType.Spot ? source.cookie : null);
        PositionFlashlightBeam();
        flashlightBeam.enabled = true;
    }

    private void SetReplacedFlashlight(Light source)
    {
        if (replacedFlashlight == source) return;
        if (replacedFlashlight) replacedFlashlight.enabled = true;
        replacedFlashlight = source;
        if (replacedFlashlight) replacedFlashlight.enabled = false;
    }

    private void RestrictViewFlashlight(Light source)
    {
        if (restrictedViewFlashlight == source) return;
        if (restrictedViewFlashlight && restrictedViewFlashlight.cullingMask == (originalViewFlashlightMask & ViewModelLayerMask))
            restrictedViewFlashlight.cullingMask = originalViewFlashlightMask;
        restrictedViewFlashlight = source;
        if (restrictedViewFlashlight)
        {
            // The held hat's stock light also lights the cave. Keep its first-person model lighting only.
            originalViewFlashlightMask = source.cullingMask;
            source.cullingMask &= ViewModelLayerMask;
        }
    }

    private void PositionFlashlightBeam()
    {
        var view = playerCamera.transform;
        // Put the beam beside the eye line so the occluder does not hide its own shadow.
        var offset = restrictedViewFlashlight
            ? view.right * 0.32f - view.up * 0.24f + view.forward * 0.12f
            : view.right * 0.20f + view.up * 0.24f + view.forward * 0.12f;
        CombinedHit obstacle;
        if (CombinedPhysics.Raycast(view.position, offset, out obstacle, offset.magnitude,
            Physics.DefaultRaycastLayers, false, activePlayer.transform))
            offset = offset.normalized * Mathf.Max(0f, obstacle.distance - 0.03f);
        var rotation = Quaternion.LookRotation(view.forward * 8f - offset, view.up);
        flashlightBeam.transform.SetPositionAndRotation(view.position + offset, rotation);
        int mask = playerCamera.cullingMask & ~FlashlightExcludedLayers;
        if (flashlightBeam.cullingMask != mask) flashlightBeam.cullingMask = mask;
    }

    private void CreateFlashlightBeam()
    {
        var node = new GameObject("Immersive Lighting - Flashlight Beam");
        node.transform.SetParent(transform, false);
        flashlightBeam = node.AddComponent<Light>();
        flashlightBeam.type = LightType.Spot;
        flashlightBeam.renderMode = LightRenderMode.ForcePixel;
        flashlightBeam.shadows = LightShadows.Soft;
        flashlightBeam.shadowStrength = 1f;
        flashlightBeam.shadowCustomResolution = 1024;
        flashlightBeam.shadowBias = 0.035f;
        flashlightBeam.shadowNormalBias = 0.15f;
        flashlightBeam.shadowNearPlane = 0.1f;
        flashlightBeam.useViewFrustumForShadowCasterCull = false;
    }

    private void UpdateFlashlightCookie(Texture source)
    {
        if (flashlightCookie && ReferenceEquals(flashlightCookieSource, source)) return;
        var softened = CreateFlashlightCookie(source);
        flashlightBeam.cookie = softened;
        if (flashlightCookie) Destroy(flashlightCookie);
        flashlightCookie = softened;
        flashlightCookieSource = source;
    }

    private static Texture2D CreateFlashlightCookie(Texture source)
    {
        const int size = 128;
        var mask = new Texture2D(size, size, TextureFormat.RGBA32, false, true)
        {
            name = "Immersive Lighting - Flashlight Falloff",
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };
        var pixels = source ? ReadTexturePixels(source, mask) : new Color32[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            var uv = new Vector2(x + 0.5f, y + 0.5f) * (2f / size) - Vector2.one;
            float radius = uv.magnitude;
            // Preserve the stock pattern inside the beam and reach zero before its square projection ends.
            float edge = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.64f, 0.97f, radius));
            int index = y * size + x;
            var pixel = source ? pixels[index] : new Color32(255, 255, 255, 255);
            pixels[index] = new Color32((byte)Mathf.RoundToInt(pixel.r * edge), (byte)Mathf.RoundToInt(pixel.g * edge),
                (byte)Mathf.RoundToInt(pixel.b * edge), (byte)Mathf.RoundToInt(pixel.a * edge));
        }
        mask.SetPixels32(pixels);
        mask.Apply(false, true);
        return mask;
    }

    private static Color32[] ReadTexturePixels(Texture source, Texture2D destination)
    {
        var previous = RenderTexture.active;
        var target = RenderTexture.GetTemporary(destination.width, destination.height, 0,
            RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
        try
        {
            Graphics.Blit(source, target);
            RenderTexture.active = target;
            destination.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0, false);
            return destination.GetPixels32();
        }
        finally
        {
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(target);
        }
    }

    private void ApplyWorldShadow(Light lamp)
    {
        var mode = lamp.type == LightType.Point ? LightShadows.Hard : LightShadows.Soft;
        shadowedLamps.Add(lamp, new OriginalShadow
        {
            Resolution = lamp.shadowCustomResolution, AppliedShadows = mode, RenderMode = lamp.renderMode
        });
        lamp.shadowCustomResolution = 256;
        lamp.renderMode = LightRenderMode.ForcePixel;
        lamp.shadows = mode;
    }

    private void UpdateHeldLanternShadows()
    {
        var tool = lightingEnabled && pointLampShadows.Value && activePlayer && activePlayer.Inventory
            ? activePlayer.Inventory.ActiveTool : null;
        var lantern = tool && tool.SavableObjectID == SavableObjectID.Lantern ? tool.GetComponentInChildren<Light>() : null;
        if (lantern && (!lantern.isActiveAndEnabled || lantern.type != LightType.Point)) lantern = null;
        if (lantern == shadowedHeldLantern) return;

        RestoreHeldLanternShadows();
        if (!lantern || (lantern.shadows != LightShadows.None && !shadowedLamps.ContainsKey(lantern))) return;
        if (!shadowedLamps.ContainsKey(lantern)) ApplyWorldShadow(lantern);
        shadowedHeldLantern = lantern;
        originalHeldLanternCasterCull = lantern.useViewFrustumForShadowCasterCull;
        lantern.useViewFrustumForShadowCasterCull = false;
    }

    private void RestoreHeldLanternShadows()
    {
        if (shadowedHeldLantern)
        {
            if (!shadowedHeldLantern.useViewFrustumForShadowCasterCull)
                shadowedHeldLantern.useViewFrustumForShadowCasterCull = originalHeldLanternCasterCull;
            OriginalShadow original;
            if (shadowedLamps.TryGetValue(shadowedHeldLantern, out original))
            {
                RestoreWorldShadow(shadowedHeldLantern, original);
                shadowedLamps.Remove(shadowedHeldLantern);
            }
        }
        shadowedHeldLantern = null;
    }

    private void ReleaseUnusedShadows(bool keepSpots, bool keepPoints)
    {
        releasedShadowLamps.Clear();
        foreach (var entry in shadowedLamps)
        {
            var lamp = entry.Key;
            if (lamp && (lamp == shadowedHeldLantern || (lamp.type == LightType.Point ? keepPoints : keepSpots))) continue;
            if (lamp) RestoreWorldShadow(lamp, entry.Value);
            releasedShadowLamps.Add(lamp);
        }
        foreach (var lamp in releasedShadowLamps) shadowedLamps.Remove(lamp);
    }

    private static void RestoreWorldShadow(Light lamp, OriginalShadow original)
    {
        if (lamp.shadows == original.AppliedShadows) lamp.shadows = LightShadows.None;
        if (lamp.shadowCustomResolution == 256) lamp.shadowCustomResolution = original.Resolution;
        if (lamp.renderMode == LightRenderMode.ForcePixel) lamp.renderMode = original.RenderMode;
    }

    private void UpdateShadowDistance(bool extend)
    {
        if (!extend)
        {
            if (shadowDistanceOverridden && Mathf.Approximately(QualitySettings.shadowDistance, appliedShadowDistance))
                QualitySettings.shadowDistance = originalShadowDistance;
            shadowDistanceOverridden = false;
            return;
        }

        float current = QualitySettings.shadowDistance;
        if (!shadowDistanceOverridden || !Mathf.Approximately(current, appliedShadowDistance))
            originalShadowDistance = current;
        float desired = Mathf.Max(originalShadowDistance, playerCamera.farClipPlane);
        if (!Mathf.Approximately(current, desired)) QualitySettings.shadowDistance = desired;
        appliedShadowDistance = desired;
        shadowDistanceOverridden = true;
    }

    private void RestoreWorldShadows()
    {
        ReleaseUnusedShadows(false, false);
        UpdateShadowDistance(false);
    }

    private void UpdateProbe(Camera camera)
    {
        if (!reflectionEnabled.Value || !probeFallback.Value || SupportsScreenReflections(camera))
        {
            if (probe) probe.enabled = false;
            RestoreWorldLamps();
            return;
        }

        if (!probe)
        {
            var node = new GameObject("Immersive Lighting - Local Reflections");
            node.transform.SetParent(transform, false);
            probe = node.AddComponent<ReflectionProbe>();
            probe.mode = ReflectionProbeMode.Realtime;
            probe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
            probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.IndividualFaces;
            probe.resolution = 64;
            probe.size = Vector3.one * 16f;
            probe.blendDistance = 3f;
            probe.intensity = 0.35f;
            probe.nearClipPlane = 0.35f;
            probe.farClipPlane = 24f;
            probe.shadowDistance = 0f;
            probe.clearFlags = ReflectionProbeClearFlags.SolidColor;
            probe.backgroundColor = Color.black;
            probe.boxProjection = true;
        }

        probe.enabled = true;
        if (Time.unscaledTime < nextProbe || (probeRender >= 0 && !probe.IsFinishedRendering(probeRender))) return;
        probe.transform.position = camera.transform.position;
        probe.cullingMask = camera.cullingMask & ~LayerMask.GetMask("UI", "BuildingGhost", "Player", "ViewModel");
        probeRender = probe.RenderProbe();
        nextProbe = Time.unscaledTime + 4f;
    }

    private static bool SupportsScreenReflections(Camera camera)
    {
        return camera.actualRenderingPath == RenderingPath.DeferredShading
            && SystemInfo.supportsMotionVectors && SystemInfo.supportsComputeShaders
            && SystemInfo.copyTextureSupport != CopyTextureSupport.None;
    }

    private static void ApplyReflections(ScreenSpaceReflections effect)
    {
        effect.active = true;
        effect.enabled.value = true;
        effect.preset.value = ScreenSpaceReflectionPreset.Custom;
        effect.resolution.value = ScreenSpaceReflectionResolution.Downsampled;
        effect.maximumIterationCount.value = 16;
        effect.maximumMarchDistance.value = 15f;
        effect.thickness.value = 8f;
        effect.distanceFade.value = 0.5f;
        effect.vignette.value = 0.6f;
    }

    private Light GetFillLight(Light[] pool, int slot)
    {
        if (pool[slot]) return pool[slot];
        pool[slot] = CreateFillLight();
        return pool[slot];
    }

    private Light CreateFillLight()
    {
        var node = new GameObject("Immersive Lighting - Reflected Fill");
        node.transform.SetParent(transform, false);
        var fill = node.AddComponent<Light>();
        fill.type = LightType.Point;
        fill.shadows = LightShadows.None;
        fill.renderMode = LightRenderMode.ForcePixel;
        return fill;
    }

    private void SetUnusedLights(int used)
    {
        for (int slot = used; slot < bounceLights.Length; slot++)
            if (bounceLights[slot]) bounceLights[slot].enabled = false;
    }

    private void UpdatePlayerShadow()
    {
        if (shadowPlayer != activePlayer || (!activePlayer && playerShadow != null))
        {
            if (playerShadow != null) playerShadow.Dispose();
            playerShadow = null;
            shadowPlayer = activePlayer;
        }
        if (!lightingEnabled || !animatedPlayerShadow.Value
            || !activePlayer || !activePlayer.isActiveAndEnabled || !activePlayer.CharacterModel)
        {
            if (playerShadow != null) playerShadow.SetActive(false);
            return;
        }
        if (playerShadow == null)
            playerShadow = MinerShadowAvatar.Create(activePlayer.CharacterModel, transform);
        if (playerShadow == null) return;
        playerShadow.SetActive(true);
        playerShadow.UpdatePose(activePlayer.transform, activePlayer.IsGrounded, Time.deltaTime);
    }

    private void OnDestroy()
    {
        ClearConveyorProbeVolumes();
        ClearNaturalLights();
        RestoreHeldLanternShadows();
        SetReplacedFlashlight(null);
        RestrictViewFlashlight(null);
        if (flashlightBeam) Destroy(flashlightBeam.gameObject);
        if (flashlightCookie) Destroy(flashlightCookie);
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneUnloaded -= OnSceneUnloaded;
        instance = null;
        if (playerShadow != null) playerShadow.Dispose();
        if (harmony != null) harmony.UnpatchSelf();
        RestoreWorldShadows();
        if (probe) Destroy(probe.gameObject);
        RestoreWorldLamps();
        foreach (var fill in bounceLights) if (fill) Destroy(fill.gameObject);
        foreach (var fill in emitterLights) if (fill) Destroy(fill.gameObject);
        foreach (var fill in ownedIndicators) if (fill) Destroy(fill.gameObject);
        foreach (var fill in ownedFurnaceLights) if (fill) Destroy(fill.gameObject);
    }

    internal static void Apply(AmbientOcclusion effect, float strength, float range)
    {
        effect.active = true;
        effect.enabled.value = true;
                effect.mode.value = AmbientOcclusionMode.ScalableAmbientObscurance;
        effect.thicknessModifier.value = 1.5f;
        effect.intensity.value = strength;
        effect.radius.value = range;
        effect.quality.value = AmbientOcclusionQuality.Low;
        effect.ambientOnly.value = false;
    }

    internal static void ApplyGlow(Bloom effect, float strength)
    {
        bool existingBloom = effect.active && effect.enabled.value && effect.intensity.value > 0f;
        if (existingBloom)
        {
            effect.intensity.value += strength;
            return;
        }

        effect.active = true;
        effect.enabled.value = true;
        effect.intensity.value = strength;
        effect.threshold.value = 1.05f;
        effect.softKnee.value = 0.35f;
        effect.diffusion.value = 4f;
        effect.fastMode.value = true;
        effect.dirtIntensity.value = 0f;
    }

    [HarmonyPatch(typeof(PostProcessManager), "UpdateSettings")]
    private static class PlayerCameraSettings
    {
        private static void Postfix(PostProcessLayer postProcessLayer, Camera camera)
        {
            if (!lightingEnabled || (!effectEnabled.Value && !glowEnabled.Value && !reflectionEnabled.Value) || !camera || camera == playerCamera || !camera.GetComponentInParent<PlayerController>()) return;
            if (effectEnabled.Value)
                Apply(postProcessLayer.GetSettings<AmbientOcclusion>(), intensity.Value, radius.Value);
            if (glowEnabled.Value)
                ApplyGlow(postProcessLayer.GetSettings<Bloom>(), glowStrength.Value);
            if (reflectionEnabled.Value && SupportsScreenReflections(camera))
                ApplyReflections(postProcessLayer.GetSettings<ScreenSpaceReflections>());
            if (!reported)
            {
                reported = true;
                log.LogInfo("Applied screen-space lighting to auxiliary camera " + camera.name + " (" + camera.actualRenderingPath + ", mask " + camera.cullingMask + ").");
            }
        }
    }
}








































internal sealed class MinerShadowAvatar : System.IDisposable
{
    private const int Latitudes = 6;
    private const int Longitudes = 8;
    private const int PartCount = 14;
    private const int VerticesPerPart = (Latitudes + 1) * (Longitudes + 1);
    private readonly GameObject body;
    private readonly Mesh shape;
    private readonly Material material;
    private readonly Renderer[] original;
    private readonly ShadowCastingMode[] originalModes;
    private readonly Vector3[] sphere = new Vector3[VerticesPerPart];
    private readonly Vector3[] vertices = new Vector3[PartCount * VerticesPerPart];
    private readonly Vector3[] normals = new Vector3[PartCount * VerticesPerPart];
    private Vector3 previousPosition;
    private float phase;
    private float gait;
    private bool active;
    private bool hasPosition;

    public static MinerShadowAvatar Create(Transform originalModel, Transform owner)
    {
        var shader = Shader.Find("Standard");
        if (!shader || !shader.isSupported) return null;
        var source = originalModel.GetComponentsInChildren<Renderer>(true);
        var casters = new List<Renderer>();
        foreach (var renderer in source)
        {
            if (!(renderer is MeshRenderer) && !(renderer is SkinnedMeshRenderer)) continue;
            if (renderer.shadowCastingMode != ShadowCastingMode.Off) casters.Add(renderer);
        }
        if (casters.Count == 0) return null;
        return new MinerShadowAvatar(casters.ToArray(), shader, owner);
    }

    private MinerShadowAvatar(Renderer[] source, Shader shader, Transform owner)
    {
        original = source;
        originalModes = new ShadowCastingMode[source.Length];
        body = new GameObject("Immersive Lighting - Miner Shadow");
        body.transform.SetParent(owner, false);
        body.SetActive(false);
        body.layer = source[0].gameObject.layer;
        material = new Material(shader) { name = "Immersive Lighting - Shadow Caster" };
        shape = new Mesh { name = "Animated miner silhouette" };
        shape.MarkDynamic();

        int cursor = 0;
        for (int lat = 0; lat <= Latitudes; lat++)
        {
            float polar = Mathf.PI * lat / Latitudes;
            for (int lon = 0; lon <= Longitudes; lon++)
            {
                float azimuth = 2f * Mathf.PI * lon / Longitudes;
                sphere[cursor++] = new Vector3(Mathf.Sin(polar) * Mathf.Cos(azimuth),
                    Mathf.Cos(polar), Mathf.Sin(polar) * Mathf.Sin(azimuth));
            }
        }

        var triangles = new int[PartCount * Latitudes * Longitudes * 6];
        cursor = 0;
        for (int part = 0; part < PartCount; part++)
        for (int row = 0; row < Latitudes; row++)
        for (int column = 0; column < Longitudes; column++)
        {
            int a = part * VerticesPerPart + row * (Longitudes + 1) + column;
            int b = a + Longitudes + 1;
            triangles[cursor++] = a;
            triangles[cursor++] = a + 1;
            triangles[cursor++] = b;
            triangles[cursor++] = a + 1;
            triangles[cursor++] = b + 1;
            triangles[cursor++] = b;
        }
        shape.vertices = vertices;
        shape.triangles = triangles;
        shape.bounds = new Bounds(Vector3.up * 0.95f, new Vector3(2f, 2.5f, 2f));
        body.AddComponent<MeshFilter>().sharedMesh = shape;
        var caster = body.AddComponent<MeshRenderer>();
        caster.sharedMaterial = material;
        caster.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
        caster.receiveShadows = false;
        caster.lightProbeUsage = LightProbeUsage.Off;
        caster.reflectionProbeUsage = ReflectionProbeUsage.Off;
    }

    public void SetActive(bool enabled)
    {
        if (active == enabled) return;
        active = enabled;
        for (int i = 0; i < original.Length; i++)
        {
            var renderer = original[i];
            if (!renderer) continue;
            if (enabled)
            {
                originalModes[i] = renderer.shadowCastingMode;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
            }
            else if (renderer.shadowCastingMode == ShadowCastingMode.Off)
                renderer.shadowCastingMode = originalModes[i];
        }
        body.SetActive(enabled);
        hasPosition = false;
    }

    public void UpdatePose(Transform player, bool grounded, float delta)
    {
        var position = player.position;
        var step = hasPosition ? position - previousPosition : Vector3.zero;
        step.y = 0f;
        float travel = step.magnitude;
        previousPosition = position;
        hasPosition = true;
        float speed = delta > 0f && travel < 0.8f ? travel / delta : 0f;
        gait = Mathf.MoveTowards(gait, grounded ? Mathf.Clamp01(speed / 3f) : 0f, delta * 7f);
        if (grounded && speed > 0.06f)
            phase = Mathf.Repeat(phase + travel * 4.4f, 2f * Mathf.PI);

        var modelBounds = original[0] ? original[0].bounds : new Bounds(position, Vector3.one * 1.8f);
        for (int index = 1; index < original.Length; index++)
            if (original[index] && original[index].enabled) modelBounds.Encapsulate(original[index].bounds);
        float height = Mathf.Clamp(modelBounds.size.y, 0.85f, 2.2f);
        body.transform.SetPositionAndRotation(new Vector3(position.x, modelBounds.min.y + 0.02f, position.z),
            Quaternion.Euler(0f, player.eulerAngles.y, 0f));
        body.transform.localScale = new Vector3(1f, height / 1.91f, 1f);

        float stride = Mathf.Sin(phase) * gait * 0.23f;
        float leftLift = grounded ? Mathf.Max(0f, Mathf.Cos(phase)) * gait * 0.1f : 0.11f;
        float rightLift = grounded ? Mathf.Max(0f, -Mathf.Cos(phase)) * gait * 0.1f : 0.14f;
        float bob = grounded ? Mathf.Abs(Mathf.Cos(phase)) * gait * 0.035f : 0f;
        float lean = height < 1.55f ? 0.09f : 0f;

        Ellipsoid(0, new Vector3(0f, 1.27f + bob, lean), new Vector3(0.26f, 0.33f, 0.145f), Quaternion.identity);
        Ellipsoid(1, new Vector3(0f, 0.99f + bob, lean * 0.5f), new Vector3(0.21f, 0.17f, 0.13f), Quaternion.identity);
        Ellipsoid(2, new Vector3(0f, 1.68f + bob, lean + 0.025f), new Vector3(0.145f, 0.17f, 0.14f), Quaternion.identity);
        Ellipsoid(3, new Vector3(0f, 1.77f + bob, lean + 0.06f), new Vector3(0.18f, 0.11f, 0.19f), Quaternion.identity);

        Leg(4, -1f, stride, leftLift, bob, grounded);
        Leg(7, 1f, -stride, rightLift, bob, grounded);
        Arm(10, -1f, -stride, bob, lean);
        Arm(12, 1f, stride, bob, lean);

        shape.vertices = vertices;
        shape.normals = normals;
    }

    private void Leg(int part, float side, float stride, float lift, float bob, bool grounded)
    {
        var hip = new Vector3(side * 0.12f, 1.02f + bob, 0f);
        var ankle = new Vector3(side * 0.15f, 0.12f + lift, stride + (grounded ? 0f : -side * 0.08f));
        var knee = (hip + ankle) * 0.5f + Vector3.forward * (0.08f + lift);
        Limb(part, hip, knee, 0.105f);
        Limb(part + 1, knee, ankle, 0.08f);
        Ellipsoid(part + 2, ankle + new Vector3(0f, -0.035f, 0.055f),
            new Vector3(0.091f, 0.075f, 0.145f), Quaternion.identity);
    }

    private void Arm(int part, float side, float swing, float bob, float lean)
    {
        var shoulder = new Vector3(side * 0.275f, 1.48f + bob, lean);
        var elbow = new Vector3(side * 0.34f, 1.21f + bob, lean + swing * 0.47f);
        var hand = new Vector3(side * 0.32f, 0.94f + bob, lean + 0.055f + swing * 0.78f);
        Limb(part, shoulder, elbow, 0.078f);
        Limb(part + 1, elbow, hand, 0.065f);
    }

    private void Limb(int part, Vector3 start, Vector3 end, float radius)
    {
        var axis = end - start;
        var orientation = Quaternion.FromToRotation(Vector3.up, axis);
        Ellipsoid(part, (start + end) * 0.5f,
            new Vector3(radius, axis.magnitude * 0.5f + radius * 0.55f, radius), orientation);
    }

    private void Ellipsoid(int part, Vector3 center, Vector3 radii, Quaternion orientation)
    {
        var inverseRadii = new Vector3(1f / radii.x, 1f / radii.y, 1f / radii.z);
        int start = part * VerticesPerPart;
        for (int index = 0; index < sphere.Length; index++)
        {
            var unit = sphere[index];
            vertices[start + index] = center + orientation * Vector3.Scale(unit, radii);
            normals[start + index] = (orientation * Vector3.Scale(unit, inverseRadii)).normalized;
        }
    }

    public void Dispose()
    {
        SetActive(false);
        Object.Destroy(body);
        Object.Destroy(shape);
        Object.Destroy(material);
    }
}

