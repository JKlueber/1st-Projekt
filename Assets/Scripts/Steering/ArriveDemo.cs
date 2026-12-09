using UnityEngine;

/// <summary>
/// Part A.3: Arrive steering behaviour in 2D (XZ plane, top-down view).
///
/// A stationary target particle sits on the plane. A second particle starts from
/// another point and ARRIVES at the target: it accelerates at first, then
/// decelerates inside 'slowRadius' so that it comes to rest at the target.
/// Euler integration:
///     velocity += acceleration * dt   (clipped to maxSpeed)
///     position += velocity * dt
/// The animation stops when the particle has arrived (close to the target and
/// almost at rest) or after 'duration' seconds, whichever comes first.
///
/// Usage: empty GameObject in a new scene (e.g. "ArriveDemo"), add this script, press Play.
/// Requires Steering.cs and Particle.cs from Assets/Scripts/Common.
/// </summary>
public class ArriveDemo : MonoBehaviour
{
    [Header("Target (stationary)")]
    public Vector3 targetPosition = new Vector3(8f, 0f, 3f);

    [Header("Arriving particle")]
    public Vector3 startPosition = new Vector3(-10f, 0f, -6f);
    public float maxAccel = 8f;
    public float maxSpeed = 6f;
    public float targetRadius = 0.1f;   // "arrived" if closer than this ...
    public float slowRadius = 6f;       // start braking inside this radius
    public float timeToTarget = 0.3f;   // smoothness of the speed change

    [Header("Simulation")]
    public float duration = 15f;
    [Tooltip("Stop when arrived (close and slow).")]
    public bool stopWhenArrived = true;
    public float stopSpeed = 0.05f;

    [Header("Rendering")]
    public float particleScale = 0.6f;
    public bool setupTopDownCamera = true;
    public float cameraHeight = 25f;
    public bool createGround = true;

    Particle target, arriver;
    float elapsed;
    bool running = true;

    void Start()
    {
        target  = MakeParticle(targetPosition, Color.red, "Target", false);
        arriver = MakeParticle(startPosition, Color.yellow, "Arriver", true);

        if (setupTopDownCamera) SetupCamera();
        if (createGround) CreateGround();
    }

    void Update()
    {
        if (!running) return;

        float dt = Time.deltaTime;
        elapsed += dt;
        if (elapsed >= duration) { running = false; return; }

        Vector3 a = Steering.Arrive(arriver.position, arriver.velocity, target.position,
                                    maxAccel, maxSpeed, targetRadius, slowRadius, timeToTarget);

        // Euler integration
        arriver.position += arriver.velocity * dt;
        arriver.velocity += a * dt;
        if (arriver.velocity.sqrMagnitude > maxSpeed * maxSpeed)
            arriver.velocity = arriver.velocity.normalized * maxSpeed;
        arriver.velocity.y = 0f;
        arriver.SyncView();

        if (stopWhenArrived)
        {
            Vector3 d = target.position - arriver.position; d.y = 0f;
            if (d.magnitude < targetRadius + 0.05f && arriver.velocity.magnitude < stopSpeed)
            {
                arriver.position = new Vector3(target.position.x, arriver.position.y, target.position.z);
                arriver.velocity = Vector3.zero;
                arriver.SyncView();
                running = false;
            }
        }
    }

    // ---------------- helpers ----------------

    Particle MakeParticle(Vector3 pos, Color color, string label, bool trail)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        go.name = label;
        Destroy(go.GetComponent<Collider>()); // no Unity physics
        go.transform.SetParent(transform);
        go.transform.localScale = Vector3.one * particleScale;

        Shader sh = Shader.Find("Universal Render Pipeline/Lit");
        if (sh == null) sh = Shader.Find("Standard");
        Material m = new Material(sh);
        m.color = color;
        go.GetComponent<Renderer>().material = m;

        if (trail)
        {
            TrailRenderer tr = go.AddComponent<TrailRenderer>();
            tr.time = 30f;
            tr.widthMultiplier = 0.15f;
            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
            if (unlit == null) unlit = Shader.Find("Sprites/Default");
            Material tm = new Material(unlit);
            tm.color = color;
            tr.material = tm;
            tr.startColor = color;
            tr.endColor = color;
        }

        Particle p = new Particle(pos, Vector3.zero);
        p.view = go.transform;
        p.SyncView();
        return p;
    }

    void SetupCamera()
    {
        Camera cam = Camera.main;
        if (cam == null) return;
        cam.transform.position = new Vector3(0f, cameraHeight, 0f);
        cam.transform.rotation = Quaternion.Euler(90f, 0f, 0f); // look straight down
    }

    void CreateGround()
    {
        GameObject g = GameObject.CreatePrimitive(PrimitiveType.Plane);
        g.name = "Ground";
        Destroy(g.GetComponent<Collider>());
        g.transform.SetParent(transform);
        g.transform.position = new Vector3(0f, -0.5f, 0f);
        g.transform.localScale = new Vector3(4f, 1f, 4f);
    }
}