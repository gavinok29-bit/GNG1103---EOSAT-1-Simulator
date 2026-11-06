using UnityEngine;
using UnityEngine.InputSystem;

public class SwitchCamera : MonoBehaviour
{
   public Camera camera1;
   public Camera camera2;

   private void Start(){

        camera1.gameObject.SetActive(true);
        camera2.gameObject.SetActive(false);
   }

    private void Update(){

        if(Keyboard.current.eKey.wasPressedThisFrame){

            camera1.gameObject.SetActive(!camera1.gameObject.activeSelf);
            camera2.gameObject.SetActive(!camera2.gameObject.activeSelf);
        }

    

    }
}
