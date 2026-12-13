using System.Collections.Generic;
using UnityEngine;

namespace KolodkaRemover
{
    public sealed class KolodkaVisibility : MonoBehaviour
    {
        private sealed class RendererState
        {
            public Renderer Renderer;
            public bool Enabled;
            public bool ForceRenderingOff;
        }

        private readonly List<RendererState> rendererStates = new List<RendererState>();

        internal int Hide()
        {
            if (rendererStates.Count != 0)
            {
                return rendererStates.Count;
            }

            foreach (Renderer renderer in GetComponentsInChildren<Renderer>(true))
            {
                string objectName = renderer.gameObject.name;
                if (objectName != "ak74m_kolodka_LOD0" && objectName != "weapon_izhmash_ak74m_kolodka_LOD0")
                {
                    continue;
                }

                rendererStates.Add(new RendererState
                {
                    Renderer = renderer,
                    Enabled = renderer.enabled,
                    ForceRenderingOff = renderer.forceRenderingOff
                });
                renderer.enabled = false;
                // Native loot visibility can enable renderers again after model creation.
                renderer.forceRenderingOff = true;
            }

            return rendererStates.Count;
        }

        internal void Restore()
        {
            int count = rendererStates.Count;
            if (count == 0)
            {
                return;
            }

            foreach (RendererState state in rendererStates)
            {
                if (state.Renderer != null)
                {
                    state.Renderer.enabled = state.Enabled;
                    state.Renderer.forceRenderingOff = state.ForceRenderingOff;
                }
            }
            rendererStates.Clear();

            Plugin plugin = Plugin.Instance;
            if (plugin != null)
            {
                plugin.ModelRestored(this, count);
            }
        }

        private void OnDestroy()
        {
            Restore();
        }
    }
}
