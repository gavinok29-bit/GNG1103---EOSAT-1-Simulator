using UnityEngine;

public class CameraFollow : MonoBehaviour
{
    public Transform satellite;
    public Vector3 offset;

    // Update is called once per frame
    void Update()
    {
        transform.position = satellite.position + offset;

    }
}
