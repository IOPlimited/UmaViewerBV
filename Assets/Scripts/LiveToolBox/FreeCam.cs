using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;

/// <summary>
/// A simple free camera to be added to a Unity game object.
/// 
/// Keys:
///	wasd / arrows	- movement
///	q/e 			- up/down (local space)
///	r/f 			- up/down (world space)
///	pageup/pagedown	- up/down (world space)
///	hold shift		- enable fast movement mode
///	right mouse  	- enable free look
///	mouse			- free look / rotation
///     
/// </summary>
public class FreeCam : MonoBehaviour
{
    /// <summary>
    /// Normal speed of camera movement.
    /// </summary>
    public float movementSpeed = 10f;

    /// <summary>
    /// Speed of camera movement when shift is held down,
    /// </summary>
    public float fastMovementSpeed = 100f;

    /// <summary>
    /// Sensitivity for free look.
    /// </summary>
    public float freeLookSensitivity = 3f;

    /// <summary>
    /// Amount to zoom the camera when using the mouse wheel.
    /// </summary>
    public float zoomSensitivity = 10f;

    /// <summary>
    /// Amount to zoom the camera when using the mouse wheel (fast mode).
    /// </summary>
    public float fastZoomSensitivity = 50f;

    /// <summary>
    /// Set to true when free looking (on right mouse button).
    /// </summary>
    private bool looking = false;
    internal Func<bool> InputAllowed;
    internal bool UseUnscaledTime;
    internal bool IsLooking => looking;
    private Func<Camera, bool> observes;
    private Camera rendering;
    private Pose savedPose;
    private float savedFov, fieldOfView;

    internal static FreeCam CreateObserver(Transform parent, Func<bool> inputAllowed, Func<Camera, bool> cameras = null)
    {
        var observer = new GameObject("Playback free camera");
        observer.transform.SetParent(parent, false);
        var view = observer.AddComponent<FreeCam>();
        view.movementSpeed = view.zoomSensitivity = 2f;
        view.fastMovementSpeed = view.fastZoomSensitivity = 10f;
        view.UseUnscaledTime = true;
        view.InputAllowed = inputAllowed;
        if (cameras != null)
        {
            view.observes = cameras;
            RenderPipelineManager.beginCameraRendering += view.BeginCamera;
            RenderPipelineManager.endCameraRendering += view.EndCamera;
        }
        return view;
    }

    internal void ResetTo(Camera shot)
    {
        if (!shot) return;
        StopLooking();
        transform.SetPositionAndRotation(shot.transform.position, shot.transform.rotation);
        fieldOfView = shot.fieldOfView;
        if (EventSystem.current) EventSystem.current.SetSelectedGameObject(null);
    }

    // Borrow the presentation camera only during its draw. Timeline updates,
    // seeks and Home always see the original shot, even when playback is paused.
    private void BeginCamera(ScriptableRenderContext context, Camera camera)
    {
        if (rendering || !observes(camera)) return;
        rendering = camera;
        savedPose = new Pose(camera.transform.position, camera.transform.rotation);
        savedFov = camera.fieldOfView;
        camera.transform.SetPositionAndRotation(transform.position, transform.rotation);
        camera.fieldOfView = fieldOfView;
    }

    private void EndCamera(ScriptableRenderContext context, Camera camera)
    {
        if (!rendering || rendering != camera) return;
        camera.transform.SetPositionAndRotation(savedPose.position, savedPose.rotation);
        camera.fieldOfView = savedFov;
        rendering = null;
    }

    void Update()
    {
        if (InputAllowed != null && !InputAllowed())
        {
            if (looking)
                StopLooking();
            return;
        }
        float deltaTime = UseUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
        var fastMode = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
        var movementSpeed = fastMode ? this.fastMovementSpeed : this.movementSpeed;

        if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow))
        {
            transform.position = transform.position + (-transform.right * movementSpeed * deltaTime);
        }

        if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow))
        {
            transform.position = transform.position + (transform.right * movementSpeed * deltaTime);
        }

        if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow))
        {
            transform.position = transform.position + (transform.forward * movementSpeed * deltaTime);
        }

        if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow))
        {
            transform.position = transform.position + (-transform.forward * movementSpeed * deltaTime);
        }

        if (Input.GetKey(KeyCode.Q))
        {
            transform.position = transform.position + (transform.up * movementSpeed * deltaTime);
        }

        if (Input.GetKey(KeyCode.E))
        {
            transform.position = transform.position + (-transform.up * movementSpeed * deltaTime);
        }

        if (Input.GetKey(KeyCode.R) || Input.GetKey(KeyCode.PageUp))
        {
            transform.position = transform.position + (Vector3.up * movementSpeed * deltaTime);
        }

        if (Input.GetKey(KeyCode.F) || Input.GetKey(KeyCode.PageDown))
        {
            transform.position = transform.position + (-Vector3.up * movementSpeed * deltaTime);
        }

        if (looking)
        {
            float newRotationX = transform.localEulerAngles.y + Input.GetAxis("Mouse X") * freeLookSensitivity;
            float newRotationY = transform.localEulerAngles.x - Input.GetAxis("Mouse Y") * freeLookSensitivity;
            transform.localEulerAngles = new Vector3(newRotationY, newRotationX, 0f);
        }

        float axis = Input.GetAxis("Mouse ScrollWheel");
        if (axis != 0)
        {
            var zoomSensitivity = fastMode ? this.fastZoomSensitivity : this.zoomSensitivity;
            transform.position = transform.position + transform.forward * axis * zoomSensitivity;
        }

        if (Input.GetKeyDown(KeyCode.Mouse1))
        {
            StartLooking();
        }
        else if (Input.GetKeyUp(KeyCode.Mouse1))
        {
            StopLooking();
        }
    }

    void OnDisable()
    {
        if (observes != null)
        {
            RenderPipelineManager.beginCameraRendering -= BeginCamera;
            RenderPipelineManager.endCameraRendering -= EndCamera;
            EndCamera(default, rendering);
        }
        StopLooking();
    }

    void OnApplicationFocus(bool focused)
    {
        if (!focused && looking)
            StopLooking();
    }

    /// <summary>
    /// Enable free looking.
    /// </summary>
    public void StartLooking()
    {
        looking = true;
        Cursor.visible = false;
        Cursor.lockState = CursorLockMode.Locked;
    }

    /// <summary>
    /// Disable free looking.
    /// </summary>
    public void StopLooking()
    {
        looking = false;
        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;
    }
}
