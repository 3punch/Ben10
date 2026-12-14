using UnityEngine;

namespace Ben10.PhaseZero
{
    /// <summary>
    /// Serialized references keep runtime-created material shader variants in player builds.
    /// Generated locally by the Editor setup command.
    /// </summary>
    public sealed class PhaseZeroShaderRegistry : ScriptableObject
    {
        public Material litOpaque;
        public Material litEmissive;
        public Material energyAdditive;
        public Material shield;
        public Material skybox;
        public Font uiFont;

        public static PhaseZeroShaderRegistry Load()
        {
            PhaseZeroShaderRegistry registry = Resources.Load<PhaseZeroShaderRegistry>("PhaseZero/PhaseZeroShaderRegistry");
            if (registry == null)
            {
                throw new System.InvalidOperationException(
                    "Phase Zero rendering registry is missing. Run 'Ben10 > Phase Zero > Create or Repair Project'.");
            }
            return registry;
        }
    }
}
