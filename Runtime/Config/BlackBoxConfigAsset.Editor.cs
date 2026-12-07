
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace AccelByte.CrashReporter
{
    public partial class BlackBoxConfigAsset
    {
        /// <summary>
        /// The asset only lives in memory with its defaults: the only file this package keeps in the
        /// project's Assets is the settings JSON. Nothing to save.
        /// </summary>
        public void Save()
        {
        }

        public void Dirty()
        {
#if UNITY_EDITOR
            EditorUtility.SetDirty(this);
#endif
        }

        /// <summary>Never written into the project's Assets (see <see cref="Save"/>).</summary>
        public static void CreateInstanceAsset(BlackBoxConfigAsset configAsset)
        {
        }
    }
}
