
using UnityEngine;

[RequireComponent(typeof(CharacterController))]
public class VRMovement : MonoBehaviour
{
    public Transform head;
    public float moveSpeed = 2f;
    public float turnSpeed = 60f;
    public float gravity = -9.81f;

    private CharacterController controller;
    private float verticalVelocity;

    void Start()
    {
        controller = GetComponent<CharacterController>();
    }

    void Update()
    {
        if (head == null) return;

        // 왼쪽 조이스틱으로 이동
        Vector2 stick = OVRInput.Get(
            OVRInput.Axis2D.PrimaryThumbstick,
            OVRInput.Controller.LTouch
        );

        Vector3 forward = head.forward;
        Vector3 right = head.right;

        forward.y = 0;
        right.y = 0;

        forward.Normalize();
        right.Normalize();

        Vector3 move = forward * stick.y + right * stick.x;

        // 오른쪽 조이스틱으로 회전
        Vector2 turnStick = OVRInput.Get(
            OVRInput.Axis2D.PrimaryThumbstick,
            OVRInput.Controller.RTouch
        );

        float turn = Mathf.Abs(turnStick.x) > 0.2f
            ? turnStick.x * turnSpeed * Time.deltaTime
            : 0f;

        // 머리 위치를 중심으로 회전
        Vector3 pivot = head.position;
        pivot.y = transform.position.y;
        transform.RotateAround(pivot, Vector3.up, turn);

        // 중력
        if (controller.isGrounded && verticalVelocity < 0)
            verticalVelocity = -2f;
        else
            verticalVelocity += gravity * Time.deltaTime;

        move = Vector3.ClampMagnitude(move, 1f);
        move = move * moveSpeed + Vector3.up * verticalVelocity;

        controller.Move(move * Time.deltaTime);
    }

    void LateUpdate()
    {
        if (head == null || controller == null) return;

        // 실제 헤드셋 위치에 맞게 충돌 캡슐 조정
        float height = Mathf.Clamp(
            head.localPosition.y, 1f, 2f
        );

        controller.height = height;

        Vector3 localHead = transform.InverseTransformPoint(head.position);
        controller.center = new Vector3(
            localHead.x, height / 2f, localHead.z
        );
    }
}
