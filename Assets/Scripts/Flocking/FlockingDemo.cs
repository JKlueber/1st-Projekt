using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Part A.4: Bird flocking (Reynolds boids) in 3D.
///
/// Every bird applies three steering rules to its neighbours:
///   - SEPARATION: steer away from birds that are too close
///   - ALIGNMENT : steer towards the average velocity of the neighbours
///   - COHESION  : steer towards the average position of the neighbours
/// Each rule returns a steering ACCELERATION (desired velocity - current velocity,
/// clipped to maxAccel), same convention as Steering.cs. The weighted sum is
/// integrated with simple Euler:
///     position += velocity * dt;   velocity += acceleration * dt  (speed clamped)
///
/// Boundary: the flying area is a box; birds WRAP AROUND (leave one side, re-enter
/// on the opposite one). Neighbour distances use the wrapped (toroidal) distance,
/// so flocks stay coherent across the border.
///
/// Extra: a PREDATOR seeks the nearest bird; birds within predatorRadius flee from it
/// (a heavily weighted extra term). Seek/Flee are the same formulas as in Steering.cs,
/// written out in 3D here because Steering.cs flattens everything onto the XZ plane.
/// Collisions between birds are ignored.
///
/// Usage: open Assets/Scenes/FlockingDemos.unity and press Play (or put this script on
/// an empty GameObject in any scene).
/// Requires Particle.cs from Assets/Scripts/Common.
/// </summary>
public class FlockingDemo : MonoBehaviour
{
    [Header("Flock")]
    public int birdCount = 150;
    public float minSpeed = 3f;
    public float maxSpeed = 7f;
    public float maxAccel = 10f;

    [Header("Neighbourhood")]
    public float neighbourRadius = 4f;
    public float separationRadius = 1.5f;

    [Header("Rule weights")]
    public float separationWeight = 1.8f;
    public float alignmentWeight = 1.0f;
    public float cohesionWeight = 0.9f;

    [Header("Area (box, wrap-around)")]
    public Vector3 areaCenter = new Vector3(0f, 8f, 0f);
    public Vector3 areaSize = new Vector3(30f, 16f, 30f);

    [Header("Predator (extra)")]
    public bool usePredator = true;
    public float predatorMaxSpeed = 8f;
    public float predatorMaxAccel = 12f;
    public float predatorRadius = 7f;       // birds flee inside this radius
    public float predatorWeight = 4f;

    [Header("Rendering")]
    public Vector3 birdScale = new Vector3(0.3f, 0.5f, 0.3f);
    public bool setupCamera = true;
    public Vector3 cameraPosition = new Vector3(0f, 14f, -38f);
    public bool createGround = true;

    readonly List<Particle> birds = new List<Particle>();
    Particle predator;
    Vector3[] accel;

    void Start()
    {
        Material birdMat = MakeMaterial(new Color(0.95f, 0.85f, 0.3f));

        for (int i = 0; i < birdCount; i++)
        {
            Vector3 pos = areaCenter + new Vector3(
                Random.Range(-0.5f, 0.5f) * areaSize.x,
                Random.Range(-0.5f, 0.5f) * areaSize.y,
                Random.Range(-0.5f, 0.5f) * areaSize.z);
            Vector3 vel = Random.onUnitSphere * Random.Range(minSpeed, maxSpeed);

            Particle b = new Particle(pos, vel);
            b.view = MakeView("Bird " + i, birdMat, birdScale);
            b.SyncView();
            birds.Add(b);
        }
        accel = new Vector3[birdCount];

        if (usePredator)
        {
            Vector3 pos = areaCenter + new Vector3(-0.5f * areaSize.x, 0f, 0f);
            predator = new Particle(pos, Vector3.right * predatorMaxSpeed);
            predator.view = MakeView("Predator", MakeMaterial(Color.red), birdScale * 2f);
            predator.SyncView();
        }

        if (setupCamera) SetupCamera();
        if (createGround) CreateGround();
    }

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        // 1) compute accelerations from the current state of ALL birds
        for (int i = 0; i < birds.Count; i++)
            accel[i] = ComputeAcceleration(i);

        // 2) Euler integration
        for (int i = 0; i < birds.Count; i++)
        {
            Particle b = birds[i];
            b.position += b.velocity * dt;
            b.velocity += accel[i] * dt;
            b.velocity = ClampSpeed(b.velocity, minSpeed, maxSpeed);
            b.position = Wrap(b.position);
            Orient(b);
        }

        if (usePredator) UpdatePredator(dt);
    }

    // ---------------- flocking rules ----------------

    Vector3 ComputeAcceleration(int index)
    {
        Particle me = birds[index];

        Vector3 sep = Vector3.zero;       // sum of "away" vectors
        Vector3 velSum = Vector3.zero;    // for alignment
        Vector3 offsetSum = Vector3.zero; // for cohesion (relative offsets, wrap-safe)
        int count = 0;

        float nr2 = neighbourRadius * neighbourRadius;

        for (int j = 0; j < birds.Count; j++)
        {
            if (j == index) continue;
            Particle o = birds[j];

            Vector3 d = WrappedDelta(me.position, o.position); // me -> other
            float dist2 = d.sqrMagnitude;
            if (dist2 > nr2 || dist2 < 1e-8f) continue;

            count++;
            velSum += o.velocity;
            offsetSum += d;

            if (dist2 < separationRadius * separationRadius)
                sep -= d / dist2; // stronger the closer the neighbour is
        }

        Vector3 a = Vector3.zero;

        if (count > 0)
        {
            Vector3 alignDesired = (velSum / count).normalized * maxSpeed;
            Vector3 cohesionDesired = (offsetSum / count).normalized * maxSpeed;

            a += alignmentWeight * SteerTo(alignDesired, me.velocity);
            a += cohesionWeight * SteerTo(cohesionDesired, me.velocity);
        }
        if (sep.sqrMagnitude > 1e-8f)
            a += separationWeight * SteerTo(sep.normalized * maxSpeed, me.velocity);

        // Predator: flee (reuses Steering.Flee idea, here in 3D with wrapped distance)
        if (usePredator && predator != null)
        {
            Vector3 d = WrappedDelta(me.position, predator.position);
            if (d.magnitude < predatorRadius)
                a += predatorWeight * SteerTo(-d.normalized * maxSpeed, me.velocity);
        }

        return Clip(a, maxAccel * 2f); // flee may need a bit more than a normal rule
    }

    /// <summary>Reynolds steering: acceleration that turns velocity towards desired velocity.</summary>
    Vector3 SteerTo(Vector3 desiredVelocity, Vector3 velocity)
    {
        return Clip(desiredVelocity - velocity, maxAccel);
    }

    // ---------------- predator ----------------

    void UpdatePredator(float dt)
    {
        // Seek the nearest bird (wrapped distance)
        Vector3 best = Vector3.zero;
        float bestDist = float.MaxValue;
        foreach (Particle b in birds)
        {
            Vector3 d = WrappedDelta(predator.position, b.position);
            float m = d.sqrMagnitude;
            if (m < bestDist) { bestDist = m; best = d; }
        }

        Vector3 desired = best.sqrMagnitude > 1e-8f ? best.normalized * predatorMaxSpeed : Vector3.zero;
        Vector3 a = Clip(desired - predator.velocity, predatorMaxAccel);

        predator.position += predator.velocity * dt;
        predator.velocity += a * dt;
        predator.velocity = ClampSpeed(predator.velocity, 0.5f * predatorMaxSpeed, predatorMaxSpeed);
        predator.position = Wrap(predator.position);
        Orient(predator);
    }

    // ---------------- wrap-around helpers ----------------

    Vector3 Wrap(Vector3 p)
    {
        Vector3 min = areaCenter - areaSize * 0.5f;
        for (int a = 0; a < 3; a++)
        {
            float s = areaSize[a];
            float rel = Mathf.Repeat(p[a] - min[a], s);
            p[a] = min[a] + rel;
        }
        return p;
    }

    /// <summary>Shortest vector from 'from' to 'to' in the periodic box.</summary>
    Vector3 WrappedDelta(Vector3 from, Vector3 to)
    {
        Vector3 d = to - from;
        for (int a = 0; a < 3; a++)
        {
            float s = areaSize[a];
            d[a] -= s * Mathf.Round(d[a] / s);
        }
        return d;
    }

    // ---------------- misc ----------------

    static Vector3 Clip(Vector3 v, float max)
    {
        return v.sqrMagnitude > max * max ? v.normalized * max : v;
    }

    static Vector3 ClampSpeed(Vector3 v, float min, float max)
    {
        float s = v.magnitude;
        if (s < 1e-6f) return Random.onUnitSphere * min;
        if (s > max) return v * (max / s);
        if (s < min) return v * (min / s);
        return v;
    }

    /// <summary>Copy state to the view and point the capsule's long axis along the velocity.</summary>
    static void Orient(Particle p)
    {
        p.SyncView();
        if (p.view != null && p.velocity.sqrMagnitude > 1e-8f)
            p.view.rotation = Quaternion.FromToRotation(Vector3.up, p.velocity);
    }

    Transform MakeView(string label, Material mat, Vector3 scale)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        go.name = label;
        Destroy(go.GetComponent<Collider>()); // no Unity physics
        go.transform.SetParent(transform);
        go.transform.localScale = scale;
        go.GetComponent<Renderer>().sharedMaterial = mat;
        return go.transform;
    }

    static Material MakeMaterial(Color color)
    {
        Shader sh = Shader.Find("Universal Render Pipeline/Lit");
        if (sh == null) sh = Shader.Find("Standard");
        Material m = new Material(sh);
        m.color = color;
        return m;
    }

    void SetupCamera()
    {
        Camera cam = Camera.main;
        if (cam == null) return;
        cam.transform.position = cameraPosition;
        cam.transform.LookAt(areaCenter);
    }

    void CreateGround()
    {
        GameObject g = GameObject.CreatePrimitive(PrimitiveType.Plane);
        g.name = "Ground";
        Destroy(g.GetComponent<Collider>());
        g.transform.SetParent(transform);
        g.transform.position = areaCenter - new Vector3(0f, areaSize.y * 0.5f + 1f, 0f);
        g.transform.localScale = new Vector3(8f, 1f, 8f);
    }

    void OnDrawGizmos()
    {
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireCube(areaCenter, areaSize);
    }
}
