using UnityEngine;

[ExecuteAlways]
public class HingeDeployer : MonoBehaviour
{
    public enum RotationAxis { X, Y, Z }

    [Header("Constrained Axis")]
    [Tooltip("Select the single axis parallel to the hinge pin")]
    public RotationAxis hingeAxis = RotationAxis.Y;
    public bool invertDirection = false;

    [Header("Deployment (0% = Folded/Stowed, 100% = Open)")]
    [Range(0f, 1f)]
    [Tooltip("0 = Folded flat against body, 1 = Fully open (90 deg outward)")]
    public float deployPercent = 0f;

    [Header("Angle Offsets")]
    [Tooltip("Angle needed to fold the panel flat against the bus")]
    public float stowedOffsetAngle = -90f;
    [Tooltip("Angle when wide open (original imported position)")]
    public float deployedOffsetAngle = 0f;

    void Update()
    {
        // 1. Clamp progress strictly between 0.0 (0%) and 1.0 (100%)
        float clampedT = Mathf.Clamp01(deployPercent);

        // 2. Interpolate strictly between stowed and deployed angles
        float angle = Mathf.Lerp(stowedOffsetAngle, deployedOffsetAngle, clampedT);
        if (invertDirection) angle = -angle;

        // 3. Constrain strictly to the chosen local single axis
        Vector3 axis = Vector3.up;
        if (hingeAxis == RotationAxis.X) axis = Vector3.right;
        else if (hingeAxis == RotationAxis.Y) axis = Vector3.up;
        else if (hingeAxis == RotationAxis.Z) axis = Vector3.forward;

        // 4. Calculate local rotation relative to parent without caching drift
        transform.localRotation = Quaternion.AngleAxis(angle, axis);
    }
}