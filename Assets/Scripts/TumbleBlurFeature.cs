using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

// =====================================================================================
//  TumbleBlurFeature — a much stronger blur for tumbling mode than URP's own depth of field
//  (whose Gaussian blur tops out at radius 1.5). TumbleWarning turns it on and off.
//
//  A URP renderer feature (on PC_Renderer and Mobile_Renderer). It blurs the world after the
//  opaque objects and the sky (Earth, satellite, Sun, stars) and before the see-through things
//  (the warning card, menus, panels, lines), with a wide 48-sample disc blur. Anything closer
//  than Blur Start (2.5 m) stays sharp. It only runs for the headset / main camera, only while
//  Strength > 0, so it costs nothing the rest of the time.
// =====================================================================================

public class TumbleBlurFeature : ScriptableRendererFeature
{
    /// <summary>0 = off, 1 = full blur (TumbleWarning fades this in and out).</summary>
    public static float Strength;
    /// <summary>The camera to blur (the headset camera); others (monitors, screenshots) are left alone.</summary>
    public static Camera TargetCamera;
    /// <summary>Set while the pause menu's AR view is on: the blur would cover the see-through background.</summary>
    public static bool Suspended;
    public static float StartMetres = 2.5f, EndMetres = 8f;

    [Tooltip("Blur radius at full strength, as a fraction of the screen height.")]
    [Range(0f, 0.12f)] public float maxRadius = 0.05f;

    Material material;
    BlurPass pass;

    public override void Create()
    {
        Shader sh = Shader.Find("Hidden/EOSAT/TumbleBlur");
        if (sh != null) material = CoreUtils.CreateEngineMaterial(sh);
        pass = new BlurPass { renderPassEvent = RenderPassEvent.BeforeRenderingTransparents };
    }

    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
    {
        if (material == null || Suspended || Strength <= 0.001f || maxRadius <= 0f) return;
        Camera cam = renderingData.cameraData.camera;
        if (TargetCamera == null || cam != TargetCamera) return;

        material.SetFloat("_TumbleBlurRadius", maxRadius * Mathf.Clamp01(Strength));
        material.SetFloat("_TumbleBlurStart", StartMetres);
        material.SetFloat("_TumbleBlurEnd", Mathf.Max(StartMetres + 0.01f, EndMetres));
        pass.material = material;
        pass.ConfigureInput(ScriptableRenderPassInput.Depth);
        renderer.EnqueuePass(pass);
    }

    protected override void Dispose(bool disposing)
    {
        CoreUtils.Destroy(material);
    }

    class BlurPass : ScriptableRenderPass
    {
        public Material material;

        public BlurPass() { requiresIntermediateTexture = true; }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            var resources = frameData.Get<UniversalResourceData>();
            if (resources.isActiveTargetBackBuffer) return;

            TextureHandle source = resources.activeColorTexture;
            TextureDesc desc = renderGraph.GetTextureDesc(source);
            desc.name = "_TumbleBlurColor";
            desc.clearBuffer = false;
            TextureHandle destination = renderGraph.CreateTexture(desc);

            // URP's own blit helper: in the headset (single pass instanced) it binds both eyes'
            // slices and draws into each, so the left and right eye both get blurred.
            var blit = new RenderGraphUtils.BlitMaterialParameters(source, destination, material, 0);
            using (IBaseRenderGraphBuilder builder = renderGraph.AddBlitPass(blit, "Tumble Blur", true))
            {
                if (resources.cameraDepthTexture.IsValid()) builder.UseTexture(resources.cameraDepthTexture, AccessFlags.Read);
            }
            // the rest of the frame (see-through UI, post-processing) draws on top of the blurred image
            resources.cameraColor = destination;
        }
    }
}
