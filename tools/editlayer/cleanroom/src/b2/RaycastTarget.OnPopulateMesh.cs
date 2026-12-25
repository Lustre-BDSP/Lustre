// Clean-room implementation of RaycastTarget.OnPopulateMesh(VertexHelper), written only from
// the clean-room batch 2 spec and its interface.

public partial class RaycastTarget
{
    /// <summary>One quad over the RectTransform's rect, tinted by <c>color</c>.</summary>
    protected override void OnPopulateMesh(UnityEngine.UI.VertexHelper vertexHelper)
    {
        // Rect read once, then clear.
        UnityEngine.Rect rect = rectTransform.rect;
        vertexHelper.Clear();

        UnityEngine.Color32 vertexColor = color;
        UnityEngine.UIVertex[] quad = new UnityEngine.UIVertex[4];

        UnityEngine.UIVertex vertex = UnityEngine.UIVertex.simpleVert;
        vertex.position = new UnityEngine.Vector3(rect.xMin, rect.yMax, 0f);
        vertex.color = vertexColor;
        vertex.uv0 = new UnityEngine.Vector2(0f, 1f);
        quad[0] = vertex;

        vertex = UnityEngine.UIVertex.simpleVert;
        vertex.position = new UnityEngine.Vector3(rect.xMax, rect.yMax, 0f);
        vertex.color = vertexColor;
        vertex.uv0 = new UnityEngine.Vector2(1f, 1f);
        quad[1] = vertex;

        vertex = UnityEngine.UIVertex.simpleVert;
        vertex.position = new UnityEngine.Vector3(rect.xMax, rect.yMin, 0f);
        vertex.color = vertexColor;
        vertex.uv0 = new UnityEngine.Vector2(1f, 0f);
        quad[2] = vertex;

        vertex = UnityEngine.UIVertex.simpleVert;
        vertex.position = new UnityEngine.Vector3(rect.xMin, rect.yMin, 0f);
        vertex.color = vertexColor;
        vertex.uv0 = new UnityEngine.Vector2(0f, 0f);
        quad[3] = vertex;

        vertexHelper.AddUIVertexQuad(quad);
    }
}
