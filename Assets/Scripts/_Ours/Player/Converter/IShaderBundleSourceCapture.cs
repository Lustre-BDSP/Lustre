// PC platform layer: exact original-bundle ownership for optional shader writers.
using System;
using System.Collections.Generic;

namespace PcConvert
{
    /// <summary>Optional companion to IShaderRewriter. Capture receives exact unmodified archive bytes before parsing.
    /// It must not mutate input, must copy any retained data, and must return an independent session per concurrent call.
    /// Capture also runs for bundles without Shader objects; unsupported input must refuse without a legacy fallback.</summary>
    public interface IShaderBundleSourceCapture
    {
        IShaderBundleRewriteSession CaptureSource(ReadOnlySpan<byte> originalBundle, string container);
    }

    /// <summary>Owns original input until bundle conversion ends. Apply runs once per Shader-containing member after
    /// ordinary conversion. sourceMemberOrdinal is the ORIGINAL archive directory index, including stream entries.
    /// Before replacement, validate the member name and all unchanged source Shader path IDs, type indices and bytes
    /// against that owned original input. Dispose runs after success or any later failure, including archive writes.
    /// This interface does not select a backend or qualify shader/resource support.</summary>
    public interface IShaderBundleRewriteSession : IDisposable
    {
        int Apply(SerializedFile target, int sourceMemberOrdinal, Dictionary<string, int> stats);
    }

    /// <summary>Optional companion on the captured session. Return the already validated original Shader name
    /// for this exact original archive member/path ID without reading the mutable target object's body. Names must
    /// be nonempty, contain no NUL and fit 16384 UTF-16 code units. Throw if the tuple is unsupported or unavailable;
    /// the converter must not fall back to decoding the original Shader. This is data, not conversion admission.</summary>
    public interface IShaderBundleSourceNameProvider
    {
        string GetRequiredSourceShaderName(int originalMemberOrdinal, long originalPathId);
    }

    /// <summary>Optional session companion called after the complete converted archive serializes successfully,
    /// before ConvertBundle returns or disposes the session. It must not mutate the bytes and must copy retained data.
    /// A failure prevents return of the converted bundle. This acknowledges conversion only, not filesystem publication
    /// or renderer readiness; callers still have to persist the bundle and its records together.</summary>
    public interface IShaderBundleRewriteCompletion
    {
        void Complete(ReadOnlySpan<byte> convertedBundle);
    }
}
