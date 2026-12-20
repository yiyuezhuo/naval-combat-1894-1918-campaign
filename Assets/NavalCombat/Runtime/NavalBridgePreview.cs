using System.Threading;
using System.Xml.Serialization;
using NavalCombat.Avalonia.Controls;
using NavalCombatCore;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace NavalCombat.Unity;

/// <summary>A camera-local view of one bridge. No session or other naval cameras are needed.</summary>
public sealed class NavalBridgePreview : IDisposable
{
    public static async Task<List<ShipClass>> ReadShipsAsync(CancellationToken token)
    {
        var source = new UnityScenarioSource(Path.Combine(UnityEngine.Application.streamingAssetsPath, "NavalCombat"));
        var xml = await source.ReadLibrary("ShipClasses.xml", token);
        // Keep deserialization off the UI thread and independent of the game's serializer cache.
        List<ShipClass> Read()
        {
            using var input = new StringReader(xml);
            var ships = (List<ShipClass>)new XmlSerializer(typeof(List<ShipClass>)).Deserialize(input);
            token.ThrowIfCancellationRequested();
            return ships.Where(s => !string.IsNullOrEmpty(s.graphicParameters?.mainBridgeId))
                .OrderBy(s => s.name?.english, StringComparer.OrdinalIgnoreCase).ToList();
        }
#if UNITY_WEBGL && !UNITY_EDITOR
        return Read();
#else
        return await Task.Run(Read, token);
#endif
    }

    readonly Mesh seaMesh;
    readonly Material sea, sky, vessel;
    readonly Skybox skybox;
    readonly GameObject stage;
    readonly MeshRenderer shipRenderer;
    readonly MeshFilter shipFilter;
    NavalWalkDeck walkDeck;
    Vector2 standingPoint;
    public Quaternion Rotation => shipRenderer.transform.rotation;
    public float FloorHeight { get; private set; }
    public ShipClass Ship { get; private set; }

    public NavalBridgePreview(Camera camera)
    {
        vessel = NavalWorld.CreateShipMaterial();
        sea = new Material(Resources.Load<Shader>("Naval/Ocean"));
        sky = new Material(Resources.Load<Shader>("Naval/Sky"));
        skybox = camera.gameObject.AddComponent<Skybox>();
        skybox.enabled = false;
        skybox.material = sky;
        var sun = new Vector3(-.4f, .8f, .5f).normalized;
        foreach (var surface in new[] { vessel, sea, sky })
            NavalWorld.SetSun(surface, sun, new Color(1, .96f, .86f), new Color(.24f, .29f, .36f), 1, VisibilityDescription.Clear);
        seaMesh = NavalWorld.CreateOceanMesh();
        stage = new GameObject("Bridge preview");
        stage.transform.SetParent(camera.transform.parent, false);
        stage.SetActive(false);
        Surface("Sea", sea).GetComponent<MeshFilter>().sharedMesh = seaMesh;
        shipRenderer = Surface("Ship", vessel);
        shipFilter = shipRenderer.GetComponent<MeshFilter>();
    }

    MeshRenderer Surface(string name, Material material)
    {
        var surface = new GameObject(name, typeof(MeshFilter));
        surface.transform.SetParent(stage.transform, false);
        var renderer = surface.AddComponent<MeshRenderer>();
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.sharedMaterial = material;
        return renderer;
    }

    public void SetShip(ShipClass ship)
    {
        if (ship == Ship) return;
        var model = new ShipLayoutMesh.Model(ship);
        var (length, beam) = NavalShipMesh.Dimensions(ship);
        var deck = new NavalWalkDeck(model, length, beam, true);
        var eye = model.Layout.Observer;
        if (!deck.TrySpawn(new Vector2((float)eye.X, (float)eye.Y), out var spawn))
            throw new InvalidOperationException(NavalText.Instance.Text("Ui.Deck.NoBridgeSpace"));

        // Leave room for the character's feet and the camera between the forward rail and the subject.
        spawn = deck.Move(spawn, Vector2.down * .72f);
        var yaw = Quaternion.Euler(0, 19, 0);
        var shadows = NavalWorld.DeckShadows(model);
        var mesh = NavalWorld.BuildShipMesh(model.Raw(), 9);
        mesh.name = "Portrait bridge";
        mesh.UploadMeshData(true);
        shipRenderer.transform.SetPositionAndRotation(yaw * new Vector3(-spawn.x, 0, -spawn.y), yaw);
        shipRenderer.SetPropertyBlock(shadows);
        if (shipFilter.sharedMesh) Object.Destroy(shipFilter.sharedMesh);
        shipFilter.sharedMesh = mesh;
        walkDeck = deck;
        standingPoint = spawn;
        Ship = ship;
        FloorHeight = deck.Height;
    }

    // Offsets are in metres along the ship axes, relative to the initial bridge position.
    public Vector3 MoveOnBridge(Vector3 offset, Vector3 delta)
    {
        var start = standingPoint + new Vector2(offset.x, offset.z);
        var end = walkDeck.Move(start, new Vector2(delta.x, delta.z)) - standingPoint;
        return new Vector3(end.x, offset.y + delta.y, end.y);
    }

    public void SetVisible(bool visible)
    {
        stage.SetActive(visible);
        skybox.enabled = visible;
    }

    public void UpdateSea() => NavalWorld.SetWaveParameters(sea, 2, Time.unscaledTime);

    public void Dispose()
    {
        if (skybox) Object.Destroy(skybox);
        if (shipFilter) Object.Destroy(shipFilter.sharedMesh);
        if (stage) Object.Destroy(stage);
        Object.Destroy(seaMesh);
        Object.Destroy(vessel);
        Object.Destroy(sea);
        Object.Destroy(sky);
    }
}
