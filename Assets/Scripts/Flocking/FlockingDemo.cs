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
/// Extra: a PREDATOR seeks the nearest bird (Steering.Seek); birds within
/// predatorRadius flee from it (Steering.Flee), with a priority over the flock rules.
/// Collisions between birds are ignored.
///
/// Usage: empty GameObject in a scene, add this script, press Play.
/// Requires Steering.cs and Particle.cs from Assets/Scripts/Common.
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
