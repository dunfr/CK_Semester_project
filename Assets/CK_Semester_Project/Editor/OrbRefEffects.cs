using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Builds the reference-video effects (dome surroundings, collapse, red impact frame, release star) as
/// particle systems with URP Particles/Unlit materials. Every material exposes Base Color + HDR Emission Color.
/// </summary>
public static class OrbRefEffects
{
    const string SurroundName = "Reference Surround";

    // ---------- materials ----------
    static Material Mat(string name, Texture2D tex, Color baseCol, Color emis, bool additive, bool twoSided = true)
    {
        var path = OrbRefAssets.Dir + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            m = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
            AssetDatabase.CreateAsset(m, path);
        }
        m.SetFloat("_Surface", 1); m.SetFloat("_Blend", additive ? 2 : 0);
        m.SetFloat("_SrcBlend", 5); m.SetFloat("_DstBlend", additive ? 1 : 10);
        m.SetFloat("_SrcBlendAlpha", 1); m.SetFloat("_DstBlendAlpha", additive ? 1 : 10);
        m.SetFloat("_ZWrite", 0); m.SetFloat("_Cull", twoSided ? 0 : 2);
        m.SetOverrideTag("RenderType", "Transparent"); m.renderQueue = 3000;
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.EnableKeyword("_EMISSION");
        m.SetShaderPassEnabled("DepthOnly", false); m.SetShaderPassEnabled("SHADOWCASTER", false);
        m.SetTexture("_BaseMap", tex); m.SetTexture("_MainTex", tex); m.SetTexture("_EmissionMap", tex);
        m.SetColor("_BaseColor", baseCol); m.SetColor("_Color", baseCol); m.SetColor("_EmissionColor", emis);
        EditorUtility.SetDirty(m);
        return m;
    }

    // ---------- particle helpers ----------
    static ParticleSystem NewPS(Transform parent, string name, Vector3 pos, Material mat, ParticleSystemRenderMode mode,
        float duration, float lifetime, int seed)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false); go.transform.localPosition = pos;
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.duration = duration; main.loop = false; main.playOnAwake = true;
        main.startLifetime = lifetime; main.startSpeed = 0f; main.startSize = 1f;
        main.startColor = Color.white; main.simulationSpace = ParticleSystemSimulationSpace.Local;
        main.scalingMode = ParticleSystemScalingMode.Hierarchy; main.maxParticles = 600; main.gravityModifier = 0f;
        ps.useAutoRandomSeed = false; ps.randomSeed = (uint)seed;
        var em = ps.emission; em.enabled = true; em.rateOverTime = 0; em.SetBursts(new ParticleSystem.Burst[0]);
        var sh = ps.shape; sh.enabled = false;
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = mat; r.renderMode = mode;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false; r.maxParticleSize = 20f;
        return ps;
    }

    static Gradient Fade(Color a, Color b, float inT, float outT, float peak = 1f)
    {
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(a, 0), new GradientColorKey(b, 1) },
            new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(peak, inT), new GradientAlphaKey(peak, outT), new GradientAlphaKey(0, 1) });
        return g;
    }
    static Gradient FadeOut(Color a, Color b, float holdT)
    {
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(a, 0), new GradientColorKey(b, 1) }, new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(1, holdT), new GradientAlphaKey(0, 1) });
        return g;
    }
    static void Rate(ParticleSystem ps, float r) { var e = ps.emission; e.rateOverTime = r; }
    static void ColorLife(ParticleSystem ps, Gradient g) { var c = ps.colorOverLifetime; c.enabled = true; c.color = g; }
    static void SizeLife(ParticleSystem ps, params (float t, float v)[] k)
    {
        var s = ps.sizeOverLifetime; s.enabled = true;
        s.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(k.Select(x => new Keyframe(x.t, x.v)).ToArray()));
    }
    static void Burst(ParticleSystem ps, params (float t, int n)[] b)
    {
        ps.emission.SetBursts(b.Select(x => new ParticleSystem.Burst(x.t, (short)x.n)).ToArray());
    }

    const string AnimPath = "Assets/CK_Semester_Project/Cinematics/FuchsiaUlt/OrbCollection/AN_OrbCollection_VFX.anim";
    const float StartF = 230f;
    static float T(float frame) => (frame - StartF) / 30f;

    /// <summary>Stretch the dome's scale collapse from frames 342-352 to 342-368, and key the whiteout volume.</summary>
    static void ExtendDomeAnimation()
    {
        var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(AnimPath);
        foreach (var b in AnimationUtility.GetCurveBindings(clip))
        {
            if (!b.path.EndsWith("Hemisphere Scale") || !b.propertyName.StartsWith("m_LocalScale")) continue;
            var c = AnimationUtility.GetEditorCurve(clip, b);
            if (c.keys[c.length - 1].time > T(360f)) continue; // already stretched
            var keys = c.keys;
            for (int i = 0; i < keys.Length; i++)
            {
                if (keys[i].time < T(342f)) continue;
                keys[i].time = T(342f) + (keys[i].time - T(342f)) * 2.6f;
                keys[i].inTangent /= 2.6f; keys[i].outTangent /= 2.6f;
            }
            c.keys = keys;
            AnimationUtility.SetEditorCurve(clip, b, c);
        }
        var wb = EditorCurveBinding.FloatCurve("Orb Whiteout Frame", typeof(Volume), "weight");
        var wc = new AnimationCurve(new Keyframe(T(230f), 0), new Keyframe(T(368.5f), 0), new Keyframe(T(370.5f), 1), new Keyframe(T(374f), .85f), new Keyframe(T(375f), 0));
        for (int i = 0; i < wc.length; i++) { AnimationUtility.SetKeyLeftTangentMode(wc, i, AnimationUtility.TangentMode.Linear); AnimationUtility.SetKeyRightTangentMode(wc, i, AnimationUtility.TangentMode.Linear); }
        AnimationUtility.SetEditorCurve(clip, wb, wc);
        EditorUtility.SetDirty(clip); AssetDatabase.SaveAssets();
    }

    // ---------- build ----------
    public static string Build()
    {
        var star = OrbRefAssets.CrossStar(); var bolt = OrbRefAssets.Bolt(); var band = OrbRefAssets.RibbonBand();
        var semi = OrbRefAssets.SemiRing(); var crack = OrbRefAssets.CrackRing(); var scorch = OrbRefAssets.Scorch();
        var fan = OrbRefAssets.ImpactFan(); var ink = OrbRefAssets.InkSlit(); var blade = OrbRefAssets.Blade();
        var dot = OrbRefAssets.SoftDot(); var disc = OrbRefAssets.FlashDisc(); var bandMesh = OrbRefAssets.BandMesh();

        var mStar = Mat("M_Ref_CrossStar", star, Color.white, new Color(2.6f, 2.5f, 2.8f), true);
        var mBolt = Mat("M_Ref_Lightning", bolt, Color.white, new Color(2.2f, 3.2f, 7f), true);
        var mRibbon = Mat("M_Ref_SwooshRibbon", band, Color.white, new Color(.05f, .05f, .06f), false);
        var mSpark = Mat("M_Ref_OrangeSpark", dot, new Color(1f, .6f, .18f), new Color(7f, 2.6f, .5f), true);
        var mCrack = Mat("M_Ref_GroundCracks", crack, Color.white, new Color(4.5f, 1.6f, .35f), true);
        var mScorch = Mat("M_Ref_GroundScorch", scorch, Color.white, Color.black, false);
        var mBlade = Mat("M_Ref_SmokeBlade", blade, Color.white, new Color(.12f, .11f, .13f), false);
        var mSemi = Mat("M_Ref_CollapseRing", semi, Color.white, new Color(3.8f, 1.5f, .45f), true);
        var mFlash = Mat("M_Ref_WhiteoutGlow", disc, Color.white, new Color(4.2f, 3.4f, 2.4f), true);
        var mFan = Mat("M_Ref_RedImpactFan", fan, Color.white, new Color(1.6f, .06f, .04f), false);
        var mInk = Mat("M_Ref_InkSilhouette", ink, Color.white, Color.black, false);
        AssetDatabase.SaveAssets();

        var root = PrefabUtility.LoadPrefabContents(OrbRefBuilder.PrefabPath);
        try
        {
            Transform Group(string prefix) => root.transform.Cast<Transform>().First(t => t.name.StartsWith(prefix));
            Transform Fresh(Transform parent, string name, Vector3 scale)
            {
                var old = parent.Find(name); if (old) UnityEngine.Object.DestroyImmediate(old.gameObject);
                var t = new GameObject(name).transform; t.SetParent(parent, false); t.localScale = scale; return t;
            }

            // ===== Dome surroundings (group 04B, scaled x3) =====
            var dome = Group("04B");
            float inv = 1f / dome.localScale.x;
            var sur = Fresh(dome.Find("Timeline Burst Motion") ?? dome, SurroundName, Vector3.one * inv);

            // swoosh ribbons
            float[] ry = { 3.3f, 2.4f, 4.3f }, rr = { 4.7f, 4.1f, 3.7f }, tx = { 12, -9, 17 }, tz = { 8, 14, -11 }, spin = { 230, -190, 280 };
            for (int i = 0; i < 3; i++)
            {
                var ps = NewPS(sur, "Swoosh Ribbon " + (i + 1), new Vector3(0, ry[i], 0), mRibbon, ParticleSystemRenderMode.Mesh, 2.4f, 1.75f, 100 + i);
                var r = ps.GetComponent<ParticleSystemRenderer>(); r.mesh = bandMesh; r.alignment = ParticleSystemRenderSpace.Local;
                var m = ps.main; m.startDelay = .1f + .14f * i; m.startSize = rr[i];
                ps.transform.localRotation = Quaternion.Euler(tx[i], 0f, tz[i]);
                var rot = ps.rotationOverLifetime; rot.enabled = true; rot.separateAxes = true; rot.x = 0f; rot.z = 0f; rot.y = spin[i] * Mathf.Deg2Rad;
                Burst(ps, (0f, 1));
                SizeLife(ps, (0f, .55f), (.3f, 1f), (1f, 1.1f));
                ColorLife(ps, Fade(Color.white, Color.white, .08f, .78f));
            }

            // forked blue lightning on the shell
            {
                var ps = NewPS(sur, "Shell Lightning", Vector3.zero, mBolt, ParticleSystemRenderMode.Billboard, 2.4f, .09f, 120);
                var m = ps.main; m.startDelay = .15f; m.startSize3D = true;
                m.startSizeX = new ParticleSystem.MinMaxCurve(1.1f, 1.9f); m.startSizeY = new ParticleSystem.MinMaxCurve(3.6f, 6.4f); m.startSizeZ = 1f;
                m.startRotation3D = true; m.startRotationZ = new ParticleSystem.MinMaxCurve(0f, 6.28f);
                Rate(ps, 24f);
                var sh = ps.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Hemisphere; sh.radius = 3.3f; sh.radiusThickness = 0f;
                sh.rotation = new Vector3(-90, 0, 0);
                ColorLife(ps, Fade(Color.white, Color.white, .15f, .6f));
            }

            // orange sparks flying off the base
            {
                var ps = NewPS(sur, "Orange Sparks", new Vector3(0, .1f, 0), mSpark, ParticleSystemRenderMode.Stretch, 2.4f, 1.1f, 130);
                var m = ps.main; m.startDelay = .08f; m.startSpeed = new ParticleSystem.MinMaxCurve(2.5f, 9f);
                m.startSize = new ParticleSystem.MinMaxCurve(.04f, .11f); m.gravityModifier = .35f; m.maxParticles = 800;
                m.startLifetime = new ParticleSystem.MinMaxCurve(.7f, 1.5f);
                Rate(ps, 150f); Burst(ps, (0f, 90));
                var sh = ps.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 42f; sh.radius = 3.0f; sh.radiusThickness = .25f; sh.rotation = new Vector3(-90, 0, 0);
                var r = ps.GetComponent<ParticleSystemRenderer>(); r.lengthScale = 2.2f; r.velocityScale = .06f;
                ColorLife(ps, Fade(new Color(1f, .75f, .3f), new Color(1f, .25f, .06f), .05f, .55f));
                SizeLife(ps, (0f, 1f), (1f, .25f));
            }
            // tiny floating embers (billboard)
            {
                var ps = NewPS(sur, "Floating Embers", new Vector3(0, .2f, 0), mSpark, ParticleSystemRenderMode.Billboard, 2.4f, 1.6f, 131);
                var m = ps.main; m.startDelay = .2f; m.startSpeed = new ParticleSystem.MinMaxCurve(.3f, 1.4f);
                m.startSize = new ParticleSystem.MinMaxCurve(.03f, .07f); m.startLifetime = new ParticleSystem.MinMaxCurve(1f, 2f); m.gravityModifier = -.05f;
                Rate(ps, 40f);
                var sh = ps.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Hemisphere; sh.radius = 4.5f; sh.radiusThickness = .5f; sh.rotation = new Vector3(-90, 0, 0);
                ColorLife(ps, Fade(new Color(1f, .7f, .3f), new Color(1f, .3f, .08f), .12f, .6f));
            }

            // glowing ground cracks + scorch splat
            {
                var ps = NewPS(sur, "Ground Scorch", new Vector3(0, .05f, 0), mScorch, ParticleSystemRenderMode.HorizontalBillboard, 2.4f, 2.3f, 140);
                var m = ps.main; m.startDelay = .05f; m.startSize = 10.4f; m.startRotation = 0.4f;
                Burst(ps, (0f, 1)); SizeLife(ps, (0f, .55f), (.2f, 1f), (1f, 1.02f));
                ColorLife(ps, Fade(Color.white, Color.white, .06f, .82f));
            }
            {
                var ps = NewPS(sur, "Ground Cracks", new Vector3(0, .07f, 0), mCrack, ParticleSystemRenderMode.HorizontalBillboard, 2.4f, 2.3f, 141);
                var m = ps.main; m.startDelay = .05f; m.startSize = 9.2f;
                Burst(ps, (0f, 1)); SizeLife(ps, (0f, .5f), (.18f, 1f), (1f, 1.04f));
                ColorLife(ps, Fade(Color.white, Color.white, .06f, .7f));
                var rot = ps.rotationOverLifetime; rot.enabled = true; rot.z = .05f;
            }

            // splashing smoke blades around the base
            {
                var ps = NewPS(sur, "Base Smoke Blades", new Vector3(0, .3f, 0), mBlade, ParticleSystemRenderMode.Billboard, 2.4f, .95f, 150);
                var m = ps.main; m.startDelay = .2f; m.startSpeed = new ParticleSystem.MinMaxCurve(.6f, 1.9f);
                m.startSize = new ParticleSystem.MinMaxCurve(.9f, 1.9f); m.startRotation = new ParticleSystem.MinMaxCurve(0f, 6.28f);
                Rate(ps, 0f); Burst(ps, (0f, 4), (.2f, 4), (.4f, 4), (.6f, 4), (.8f, 4), (1f, 4), (1.2f, 4), (1.4f, 4), (1.6f, 4));
                var sh = ps.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Circle; sh.radius = 3.2f; sh.radiusThickness = .2f;
                sh.rotation = new Vector3(-90, 0, 0);
                SizeLife(ps, (0f, .6f), (1f, 1.5f));
                ColorLife(ps, Fade(Color.white, new Color(.7f, .68f, .75f), .1f, .5f, .85f));
            }

            // collapse ring + whiteout glow at the end of the dome (frames 368-375)
            {
                var ps = NewPS(sur, "Collapse Ring", new Vector3(0, 0, 0), mSemi, ParticleSystemRenderMode.Billboard, 2.5f, .12f, 160);
                var m = ps.main; m.startDelay = 2.22f; m.startSize = 7.0f; Burst(ps, (0f, 1));
                SizeLife(ps, (0f, .93f), (1f, 1.08f)); ColorLife(ps, Fade(Color.white, Color.white, .1f, .6f));
                var r = ps.GetComponent<ParticleSystemRenderer>(); r.alignment = ParticleSystemRenderSpace.View;
            }
            {
                var mHaze = Mat("M_Ref_WhiteoutHaze", dot, new Color(1f, .5f, .2f), new Color(4.0f, 1.6f, .5f), true);
                var ps = NewPS(sur, "Whiteout Dome", new Vector3(0, 0, 0), mFlash, ParticleSystemRenderMode.Billboard, 2.5f, .16f, 161);
                var m = ps.main; m.startDelay = 2.31f; m.startSize = 12.5f; Burst(ps, (0f, 1));
                SizeLife(ps, (0f, .8f), (1f, 1.1f)); ColorLife(ps, Fade(Color.white, Color.white, .12f, .75f));
                ps.GetComponent<ParticleSystemRenderer>().sortingFudge = -50f;
                var ph = NewPS(sur, "Whiteout Haze", new Vector3(0, 2.0f, 0), mHaze, ParticleSystemRenderMode.Billboard, 2.5f, .18f, 162);
                var mh = ph.main; mh.startDelay = 2.29f; mh.startSize3D = true; mh.startSizeX = 40f; mh.startSizeY = 22f; mh.startSizeZ = 1f; Burst(ph, (0f, 1));
                ColorLife(ph, Fade(Color.white, Color.white, .15f, .75f, .8f));
                ph.GetComponent<ParticleSystemRenderer>().sortingFudge = -40f;
            }

            // pink landing flash at frame 301 (start of the dome group)
            {
                var mPinkStar = Mat("M_Ref_PinkFlashStar", star, new Color(1f, .55f, .9f), new Color(6f, 1.8f, 4.6f), true);
                var mPinkGlow = Mat("M_Ref_PinkFlashGlow", dot, new Color(1f, .4f, .8f), new Color(5f, 1.2f, 3.6f), true);
                var ps = NewPS(sur, "Pink Flash Star 301F", new Vector3(0, .9f, 0), mPinkStar, ParticleSystemRenderMode.Billboard, 1f, .3f, 200);
                var m = ps.main; m.startSize = 24f; m.startRotation = .05f; Burst(ps, (0f, 1));
                SizeLife(ps, (0f, .6f), (.2f, 1f), (1f, 1.25f)); ColorLife(ps, FadeOut(Color.white, Color.white, .3f));
                ps.GetComponent<ParticleSystemRenderer>().sortingFudge = -20f;
                var pg = NewPS(sur, "Pink Flash Glow 301F", new Vector3(0, 1.2f, 0), mPinkGlow, ParticleSystemRenderMode.Billboard, 1f, .34f, 201);
                var mg = pg.main; mg.startSize = 16f; Burst(pg, (0f, 1));
                SizeLife(pg, (0f, .7f), (.3f, 1f), (1f, 1.2f)); ColorLife(pg, FadeOut(Color.white, Color.white, .3f));
                pg.GetComponent<ParticleSystemRenderer>().sortingFudge = -10f;
            }

            // ===== Red impact frame art at 375F (group 05) =====
            var eruption = Group("05");
            var rf = Fresh(eruption, "Reference Impact Frame", Vector3.one);
            {
                var ps = NewPS(rf, "Red Burst Fan", new Vector3(0, 1.4f, -.6f), mFan, ParticleSystemRenderMode.Billboard, 1f, .2f, 170);
                var m = ps.main; m.startSize3D = true; m.startSizeX = 5.2f; m.startSizeY = 3.6f; m.startSizeZ = 1f; Burst(ps, (0f, 1));
                SizeLife(ps, (0f, .86f), (.4f, 1f), (1f, 1.12f)); ColorLife(ps, Fade(Color.white, Color.white, .05f, .65f));
            }
            {
                var ps = NewPS(rf, "Ink Slit", new Vector3(0, 1.3f, -.7f), mInk, ParticleSystemRenderMode.Billboard, 1f, .22f, 171);
                var m = ps.main; m.startDelay = .04f; m.startSize3D = true; m.startSizeX = .9f; m.startSizeY = 3.0f; m.startSizeZ = 1f; Burst(ps, (0f, 1));
                SizeLife(ps, (0f, .5f), (.25f, 1f), (1f, 1.1f)); ColorLife(ps, Fade(Color.white, Color.white, .08f, .8f));
            }
            for (int i = 0; i < 3; i++)
            {
                var ps = NewPS(rf, "Ink Stroke " + (i + 1), new Vector3(0, .8f + .45f * i, -.75f), mInk, ParticleSystemRenderMode.Billboard, 1f, .2f, 175 + i);
                var m = ps.main; m.startDelay = .05f + .02f * i; m.startSize3D = true; m.startSizeX = .38f; m.startSizeY = 2.4f + .5f * i; m.startSizeZ = 1f;
                m.startRotation3D = true; m.startRotationZ = (90f + (i - 1) * 5f) * Mathf.Deg2Rad; Burst(ps, (0f, 1));
                ColorLife(ps, Fade(Color.white, Color.white, .1f, .8f));
            }

            // the old white detonation is replaced by the whiteout + red frame; the pillar emerges after the red frame
            foreach (var n in new[] { "White-Hot Detonation", "Detonation Glare", "White Hot Vertical Core", "Eruption Shockwave" })
            { var t = eruption.Find(n); if (t) t.gameObject.SetActive(false); }
            if (eruption.Find("~pillar-delayed") == null)
            {
                foreach (var ps in eruption.GetComponentsInChildren<ParticleSystem>(true))
                {
                    if (ps.transform.IsChildOf(rf)) continue;
                    var mm = ps.main; var d = mm.startDelay;
                    if (d.mode == ParticleSystemCurveMode.Constant) mm.startDelay = d.constant + .2f;
                }
                new GameObject("~pillar-delayed").transform.SetParent(eruption, false);
            }

            // reference-style tapered lava pillar: dark body + glowing flame streaks (appears after the red frame)
            {
                var pf = OrbRefAssets.PillarFlame(); var cone = OrbRefAssets.PillarCone();
                var mBody = Mat("M_Ref_PillarBody", pf, new Color(.36f, .09f, .2f, .92f), Color.black, false);
                var mGlow = Mat("M_Ref_PillarGlow", pf, Color.white, new Color(3.4f, 1.5f, .45f), true);
                var rp = Fresh(eruption, "Reference Pillar", Vector3.one);
                for (int k = 0; k < 2; k++)
                {
                    var ps = NewPS(rp, k == 0 ? "Pillar Cone Body" : "Pillar Cone Glow", Vector3.zero, k == 0 ? mBody : mGlow, ParticleSystemRenderMode.Mesh, 2.8f, 2.55f, 210 + k);
                    var r = ps.GetComponent<ParticleSystemRenderer>(); r.mesh = cone; r.alignment = ParticleSystemRenderSpace.Local;
                    var m = ps.main; m.startDelay = .2f; m.startSize3D = true; m.startSizeX = 2.3f; m.startSizeY = 9f; m.startSizeZ = 2.3f;
                    Burst(ps, (0f, 1));
                    var rot = ps.rotationOverLifetime; rot.enabled = true; rot.separateAxes = true; rot.x = 0f; rot.z = 0f; rot.y = (k == 0 ? 90f : 210f) * Mathf.Deg2Rad;
                    var s = ps.sizeOverLifetime; s.enabled = true; s.separateAxes = true;
                    s.x = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, .75f), new Keyframe(.06f, 1f), new Keyframe(.8f, .95f), new Keyframe(1f, .12f)));
                    s.y = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, .08f), new Keyframe(.05f, 1f), new Keyframe(1f, 1f)));
                    s.z = s.x;
                    var g = new Gradient();
                    if (k == 0) g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(new Color(.55f, .55f, .6f), .75f), new GradientColorKey(new Color(.4f, .4f, .45f), 1) },
                        new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, .04f), new GradientAlphaKey(1, .8f), new GradientAlphaKey(0, 1) });
                    else g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(new Color(1f, .5f, .3f), .7f), new GradientColorKey(new Color(.8f, .15f, .1f), 1) },
                        new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(.95f, .04f), new GradientAlphaKey(.95f, .55f), new GradientAlphaKey(.25f, .7f), new GradientAlphaKey(0, .85f) });
                    ColorLife(ps, g);
                }
                {
                    var sc = NewPS(rp, "Pillar Base Scorch", new Vector3(0, .05f, 0), mScorch, ParticleSystemRenderMode.HorizontalBillboard, 2.8f, 2.7f, 220);
                    var ms = sc.main; ms.startDelay = .2f; ms.startSize = 6.8f; Burst(sc, (0f, 1));
                    SizeLife(sc, (0f, .6f), (.08f, 1f), (1f, 1.05f)); ColorLife(sc, Fade(Color.white, Color.white, .03f, .85f));
                    var bl = NewPS(rp, "Pillar Lightning", new Vector3(0, 2.6f, 0), mBolt, ParticleSystemRenderMode.Billboard, 2.8f, .08f, 221);
                    var mb = bl.main; mb.startDelay = .45f; mb.startSize3D = true; mb.startSizeX = new ParticleSystem.MinMaxCurve(.9f, 1.5f); mb.startSizeY = new ParticleSystem.MinMaxCurve(2.8f, 5.0f); mb.startSizeZ = 1f;
                    mb.startRotation3D = true; mb.startRotationZ = new ParticleSystem.MinMaxCurve(-.3f, .3f);
                    Rate(bl, 7f);
                    var sb2 = bl.shape; sb2.enabled = true; sb2.shapeType = ParticleSystemShapeType.Box; sb2.scale = new Vector3(2.4f, 5f, .6f);
                    ColorLife(bl, Fade(Color.white, Color.white, .15f, .6f));
                }
            }

            // ===== Release cross-star flash at 254F (group 02) =====
            var release = Group("02");
            var cs = Fresh(release, "Reference Cross Flash", Vector3.one);
            {
                var ps = NewPS(cs, "Cross Star", Vector3.zero, mStar, ParticleSystemRenderMode.Billboard, 1f, .22f, 190);
                var m = ps.main; m.startSize = 7.5f; m.startRotation = .08f; Burst(ps, (0f, 1));
                SizeLife(ps, (0f, .55f), (.3f, 1f), (1f, 1.2f)); ColorLife(ps, Fade(Color.white, Color.white, .1f, .45f));
            }

            // ===== keep the dome alive until the collapse ring (frame ~366) =====
            foreach (var ps in dome.GetComponentsInChildren<ParticleSystem>(true))
            {
                if (ps.transform.IsChildOf(sur)) continue;
                bool shell = ps.name is "Dark Violet Hemisphere" or "Living Pink Surface" or "Hemispherical Magenta Highlights"
                    or "Orbit Ribbon 1" or "Orbit Ribbon 2" or "Orbit Ribbon 3" or "Floating Petal Heart";
                if (!shell) continue;
                var mm = ps.main;
                if (mm.startLifetime.mode == ParticleSystemCurveMode.Constant)
                    mm.startLifetime = ps.name == "Floating Petal Heart" ? 2.0f : 2.25f;
            }

            // ===== whiteout volume (frames 369-375) =====
            {
                var old = root.transform.Find("Orb Whiteout Frame"); if (old) UnityEngine.Object.DestroyImmediate(old.gameObject);
                var src = root.transform.Find("Red Impact Frame");
                var clone = UnityEngine.Object.Instantiate(src.gameObject, root.transform);
                clone.name = "Orb Whiteout Frame";
                var vol = clone.GetComponent<Volume>();
                var profPath = OrbRefAssets.Dir + "Orb Whiteout Frame.asset";
                var prof = AssetDatabase.LoadAssetAtPath<VolumeProfile>(profPath);
                if (prof == null)
                {
                    prof = ScriptableObject.CreateInstance<VolumeProfile>();
                    AssetDatabase.CreateAsset(prof, profPath);
                    var ca = prof.Add<ColorAdjustments>(true);
                    ca.postExposure.Override(1.0f); ca.colorFilter.Override(new Color(1f, .62f, .38f)); ca.saturation.Override(0f);
                    EditorUtility.SetDirty(prof); AssetDatabase.SaveAssets();
                }
                vol.sharedProfile = prof; vol.weight = 0f;
            }

            PrefabUtility.SaveAsPrefabAsset(root, OrbRefBuilder.PrefabPath);
            ExtendDomeAnimation();
            return "built";
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }
}
