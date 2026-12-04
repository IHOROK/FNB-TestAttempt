using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static class GenerateExplosionPrefab
{
    [MenuItem("Tools/Generate Fire Extinguisher Blast Prefab")]
    public static void Generate()
    {
        const string texturePath = "Assets/Resources/SoftSmokeParticle.asset";
        const string materialPath = "Assets/Resources/ExtinguisherSmoke.mat";
        const string prefabPath = "Assets/Resources/FireExtinguisherBlast.prefab";
        var texture = new Texture2D(64, 64, TextureFormat.RGBA32, false, true) { name = "Soft smoke particle", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
        var pixels = new Color[4096];
        var center = new Vector2(31.5f, 31.5f);
        for (var y = 0; y < 64; y++) for (var x = 0; x < 64; x++) { var d = Vector2.Distance(new Vector2(x,y), center) / 32f; pixels[y*64+x] = new Color(1,1,1,1-Mathf.SmoothStep(.2f,1f,d)); }
        texture.SetPixels(pixels); texture.Apply(false, false); AssetDatabase.CreateAsset(texture, texturePath);
        var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (shader == null) throw new System.Exception("URP Particles Unlit shader unavailable.");
        var mat = new Material(shader) { name = "Extinguisher smoke cloud material" };
        mat.SetTexture("_BaseMap", texture); mat.SetFloat("_Surface",1); mat.SetFloat("_Blend",0); mat.SetFloat("_SrcBlend",(float)BlendMode.SrcAlpha); mat.SetFloat("_DstBlend",(float)BlendMode.OneMinusSrcAlpha); mat.SetFloat("_ZWrite",0); mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); mat.DisableKeyword("_SURFACE_TYPE_OPAQUE"); mat.renderQueue=(int)RenderQueue.Transparent;
        AssetDatabase.CreateAsset(mat, materialPath);
        var go = new GameObject("Fire Extinguisher Blast"); var ps=go.AddComponent<ParticleSystem>(); var main=ps.main;
        main.playOnAwake=false; main.loop=false; main.duration=.8f; main.startLifetime=new ParticleSystem.MinMaxCurve(2,3); main.startSpeed=new ParticleSystem.MinMaxCurve(.5f,1.8f); main.startSize=new ParticleSystem.MinMaxCurve(.45f,.9f); main.startColor=new Color(.78f,.82f,.86f,.38f); main.gravityModifier=-.12f; main.maxParticles=96; main.simulationSpace=ParticleSystemSimulationSpace.World;
        var em=ps.emission; em.rateOverTime=0; em.SetBursts(new[]{new ParticleSystem.Burst(0,58)});
        var sh=ps.shape; sh.shapeType=ParticleSystemShapeType.Hemisphere; sh.radius=.5f; sh.radiusThickness=.65f;
        var cl=ps.colorOverLifetime; cl.enabled=true; var gr=new Gradient(); gr.SetKeys(new[]{new GradientColorKey(new Color(.72f,.76f,.8f),0),new GradientColorKey(new Color(.88f,.9f,.92f),.55f),new GradientColorKey(new Color(.76f,.79f,.82f),1)},new[]{new GradientAlphaKey(0,0),new GradientAlphaKey(.42f,.12f),new GradientAlphaKey(.3f,.55f),new GradientAlphaKey(0,1)}); cl.color=gr;
        var sz=ps.sizeOverLifetime; sz.enabled=true; sz.size=new ParticleSystem.MinMaxCurve(1,new AnimationCurve(new Keyframe(0,.45f),new Keyframe(.45f,1.1f),new Keyframe(1,1.45f)));
        var rend=go.GetComponent<ParticleSystemRenderer>(); rend.renderMode=ParticleSystemRenderMode.Billboard; rend.alignment=ParticleSystemRenderSpace.View; rend.sharedMaterial=mat;
        PrefabUtility.SaveAsPrefabAsset(go,prefabPath); Object.DestroyImmediate(go); AssetDatabase.SaveAssets(); AssetDatabase.Refresh(); Debug.Log("Generated " + prefabPath);
    }
}
