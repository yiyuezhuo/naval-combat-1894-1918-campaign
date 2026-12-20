using UnityEditor.AddressableAssets.Build;
using UnityEditor.AddressableAssets.Build.DataBuilders;

namespace IndexedCharacters.Editor
{
    public sealed class WardrobePackedBuild : BuildScriptPackedMode
    {
        public override string Name => "Wardrobe release (packed)";

        protected override TResult BuildDataImplementation<TResult>(AddressablesDataBuilderInput input)
        {
            bool restore = WardrobeReleaseBuild.Begin(player: false);
            try { return base.BuildDataImplementation<TResult>(input); }
            finally { if (restore) WardrobeReleaseBuild.Restore(); }
        }
    }
}
