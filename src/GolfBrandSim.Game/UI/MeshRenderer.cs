using GolfBrandSim.Core.Design;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace GolfBrandSim.Game.UI;

/// <summary>
/// Draws a design's triangle mesh in 3D with flat shading. Positions are turned and lit on the CPU each frame and
/// drawn with an orthographic camera, so the preview needs no shaders or content files.
/// </summary>
public sealed class MeshRenderer
{
    private static readonly Vector3 LightDirection = Vector3.Normalize(new Vector3(-0.45f, 0.75f, 0.5f));

    private const int MaxPrimitivesPerCall = 60_000;

    private static readonly RasterizerState NoCulling = new() { CullMode = CullMode.None };

    private BasicEffect? _effect;
    private VertexPositionColor[] _vertices = [];
    private Mesh? _mesh;
    private Func<MeshTriangle, Color> _colorOf = _ => Color.Gray;
    private Vector3 _centre;
    private float _radius = 1;

    /// <summary>Turn around the vertical axis (radians).</summary>
    public float Yaw { get; set; } = -0.6f;

    /// <summary>Tilt towards the viewer (radians).</summary>
    public float Pitch { get; set; } = 0.45f;

    /// <summary>Uses this mesh from now on. Colours come from <paramref name="colorOf"/>.</summary>
    public void SetMesh(Mesh? mesh, Func<MeshTriangle, Color> colorOf)
    {
        _mesh = mesh;
        _colorOf = colorOf;
        if (mesh is null || mesh.Triangles.Count == 0)
            return;

        var min = new Vector3(float.MaxValue);
        var max = new Vector3(float.MinValue);
        foreach (var t in mesh.Triangles)
        {
            foreach (var v in new[] { t.A, t.B, t.C })
            {
                var p = ToWorld(v);
                min = Vector3.Min(min, p);
                max = Vector3.Max(max, p);
            }
        }

        _centre = (min + max) / 2;
        _radius = Math.Max(1, (max - min).Length() / 2);
        if (_vertices.Length != mesh.Triangles.Count * 3)
            _vertices = new VertexPositionColor[mesh.Triangles.Count * 3];
    }

    public bool HasMesh => _mesh is { Triangles.Count: > 0 };

    /// <summary>Head coordinates (X toe, Y back from the face, Z up) to a right-handed Y-up frame facing the viewer.</summary>
    private static Vector3 ToWorld(V3 v) => new((float)v.X, (float)v.Z, (float)v.Y);

    public void Draw(GraphicsDevice device)
    {
        if (_mesh is null || _mesh.Triangles.Count == 0)
            return;

        var rotation = Matrix.CreateRotationY(Yaw) * Matrix.CreateRotationX(Pitch);
        var i = 0;
        foreach (var t in _mesh.Triangles)
        {
            var a = Vector3.Transform(ToWorld(t.A) - _centre, rotation);
            var b = Vector3.Transform(ToWorld(t.B) - _centre, rotation);
            var c = Vector3.Transform(ToWorld(t.C) - _centre, rotation);
            var normal = Vector3.Cross(b - a, c - a);
            var shade = 0.35f;
            if (normal.LengthSquared() > 1e-12f)
                shade += 0.65f * MathF.Abs(Vector3.Dot(Vector3.Normalize(normal), LightDirection));

            var baseColor = _colorOf(t).ToVector3();
            var color = new Color(baseColor * shade);
            _vertices[i++] = new VertexPositionColor(a, color);
            _vertices[i++] = new VertexPositionColor(b, color);
            _vertices[i++] = new VertexPositionColor(c, color);
        }

        _effect ??= new BasicEffect(device) { VertexColorEnabled = true, LightingEnabled = false };
        var viewport = device.Viewport;
        var aspect = viewport.Width / (float)Math.Max(1, viewport.Height);
        var halfHeight = _radius * 1.1f;
        var halfWidth = halfHeight * aspect;
        if (aspect < 1)
        {
            halfWidth = _radius * 1.1f;
            halfHeight = halfWidth / aspect;
        }

        _effect.World = Matrix.Identity;
        _effect.View = Matrix.Identity;
        _effect.Projection = Matrix.CreateOrthographicOffCenter(-halfWidth, halfWidth, -halfHeight, halfHeight,
            -_radius * 4, _radius * 4);

        device.Clear(ClearOptions.DepthBuffer, Color.Transparent, 1f, 0);
        device.DepthStencilState = DepthStencilState.Default;
        device.RasterizerState = NoCulling;
        device.BlendState = BlendState.Opaque;

        foreach (var pass in _effect.CurrentTechnique.Passes)
        {
            pass.Apply();
            // Reach-profile devices cap one draw call at 65535 primitives.
            for (var start = 0; start < _mesh.Triangles.Count; start += MaxPrimitivesPerCall)
            {
                var count = Math.Min(MaxPrimitivesPerCall, _mesh.Triangles.Count - start);
                device.DrawUserPrimitives(PrimitiveType.TriangleList, _vertices, start * 3, count);
            }
        }
    }
}
