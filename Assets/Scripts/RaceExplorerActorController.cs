using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

public sealed class RaceExplorerActorController : MonoBehaviour
{
	public float Speed = 2.5f;

	public float SprintMultiplier = 2.2f;

	private readonly List<MeshCollider> ground = new List<MeshCollider>();

	private Camera _camera;

	internal const string Walk = "3d/motion/event/body/type00/anm_eve_type00_walk01_loop";

	internal static readonly string[] MotionPaths = new string[4] { "3d/motion/event/body/type00/anm_eve_type00_walk01_loop", "3d/motion/racemain/body/type01/anm_rac_type01_run02_base", "3d/motion/racemain/body/type99/anm_rac_type12_run05_base", "3d/motion/racemain/body/type99/anm_rac_type12_run03_base" };

	private readonly AnimationClip[] clips = new AnimationClip[5];

	private readonly AnimationClipPlayable[] players = new AnimationClipPlayable[5];

	private PlayableGraph mixerGraph;

	private AnimationMixerPlayable mixer;

	internal readonly AnimationClip[] sourceClips = new AnimationClip[5];

	private UmaContainerCharacter actor;

	private Transform sky;

	private int view;

	private bool menu;

	internal float multiplier;

	private float phase;

	private float cap = 12f;

	private Vector3 velocity;

	private Vector3 freePosition;

	internal const string FootBank = "sound/s/snd_sfx_race_000";

	private readonly AudioClip[] feet = new AudioClip[4];

	private AudioSource footSource;

	private bool dirtSurface;

	private int lastStep = -1;

	internal int gait = -1;

	private float _cameraYaw;

	private float _cameraPitch = 14f;

	private float _cameraDistance = 5f;

	internal void InstallGround(Transform world)
	{
		MeshFilter[] componentsInChildren = world.GetComponentsInChildren<MeshFilter>();
		foreach (MeshFilter meshFilter in componentsInChildren)
		{
			Mesh sharedMesh = meshFilter.sharedMesh;
			if ((bool)sharedMesh && (sharedMesh.name.StartsWith("turf", StringComparison.OrdinalIgnoreCase) || sharedMesh.name.StartsWith("dirt", StringComparison.OrdinalIgnoreCase) || sharedMesh.name.StartsWith("base_lm", StringComparison.OrdinalIgnoreCase)))
			{
				MeshCollider meshCollider = meshFilter.gameObject.AddComponent<MeshCollider>();
				meshCollider.sharedMesh = sharedMesh;
				ground.Add(meshCollider);
			}
		}
		Physics.SyncTransforms();
		if (PlaceOnGround(transform.position))
		{
			return;
		}
		foreach (MeshCollider item in ground)
		{
			Mesh sharedMesh2 = item.sharedMesh;
			if (!sharedMesh2.isReadable)
			{
				continue;
			}
			Vector3[] vertices = sharedMesh2.vertices;
			int[] triangles = sharedMesh2.triangles;
			for (int j = 0; j + 2 < triangles.Length; j += 3)
			{
				Vector3 position = (vertices[triangles[j]] + vertices[triangles[j + 1]] + vertices[triangles[j + 2]]) / 3f;
				if (PlaceOnGround(item.transform.TransformPoint(position)))
				{
					return;
				}
			}
		}
	}

	internal bool PlaceOnGround(Vector3 point)
	{
		float num = float.PositiveInfinity;
		foreach (MeshCollider item in ground)
		{
			Bounds bounds = item.bounds;
			if (point.x < bounds.min.x || point.x > bounds.max.x || point.z < bounds.min.z || point.z > bounds.max.z)
			{
				continue;
			}
			Vector3 origin = new Vector3(point.x, bounds.max.y + 1f, point.z);
			if (item.Raycast(new Ray(origin, Vector3.down), out var hitInfo, bounds.size.y + 2f) && !(hitInfo.normal.y < 0.5f))
			{
				float num2 = Mathf.Abs(hitInfo.point.y - point.y);
				if (!(num2 >= num))
				{
					num = num2;
					dirtSurface = item.sharedMesh.name.StartsWith("dirt", StringComparison.OrdinalIgnoreCase);
					transform.position = hitInfo.point;
				}
			}
		}
		return !float.IsPositiveInfinity(num);
	}

	private void OnDestroy()
	{
		if (mixerGraph.IsValid())
		{
			mixerGraph.Destroy();
		}
		AudioClip[] array = feet;
		foreach (AudioClip audioClip in array)
		{
			if ((bool)audioClip)
			{
				UnityEngine.Object.Destroy(audioClip);
			}
		}
	}

	private void TickSteps()
	{
		if (gait <= 0 || !footSource || !actor)
		{
			return;
		}
		int num = FootstepPhase(out var _);
		if (num != lastStep)
		{
			lastStep = num;
			AudioClip audioClip = feet[(dirtSurface ? 2 : 0) + (num & 1)];
			if ((bool)audioClip)
			{
				footSource.PlayOneShot(audioClip);
			}
		}
	}

	private int FootstepPhase(out float normalized)
	{
		AnimatorStateInfo currentAnimatorStateInfo = actor.UmaAnimator.GetCurrentAnimatorStateInfo(0);
		Mathf.Max(1f, currentAnimatorStateInfo.length);
		normalized = Mathf.Repeat(currentAnimatorStateInfo.normalizedTime, 1f);
		return Mathf.FloorToInt(normalized * 2f);
	}

	internal void Configure(Camera camera, Transform dome, int characterId)
	{
		_camera = camera;
		sky = dome;
		actor = GetComponent<UmaContainerCharacter>();
		footSource = gameObject.AddComponent<AudioSource>();
		footSource.playOnAwake = false;
		footSource.spatialBlend = 0.65f;
		int num = 0;
		try
		{
			string[] array = new string[2] { "turf", "dirt" };
			foreach (string text in array)
			{
				string[] array2 = new string[2] { "L", "R" };
				foreach (string text2 in array2)
				{
					feet[num++] = GachaPreviewAudio.Decode("sound/s/snd_sfx_race_000", "snd_sfx_race_foot_" + text + "_" + text2);
				}
			}
		}
		catch (Exception ex)
		{
			Debug.LogWarning("[RaceExplorer] 脚步声加载失败 " + ex.Message);
		}
		Debug.LogWarning("[RaceExplorer] 已加载比赛脚步声 " + feet.Count((AudioClip clip) => (bool)clip && clip.samples > 0) + "/4");
		actor.StopPreviewIdle();
		actor.UmaAnimator.applyRootMotion = false;
		actor.UmaAnimator.SetLayerWeight(0, 1f);
		actor.SetEyeTracking(isOn: false);
		string[] array3 = new string[1] { $"3d/motion/event/body/chara/chr{characterId}_00/anm_eve_chr{characterId}_00_idle01_loop" }.Concat(MotionPaths).ToArray();
		for (int num2 = 0; num2 < array3.Length; num2++)
		{
			string fileName = Path.GetFileName(array3[num2]);
			UmaDatabaseEntry umaDatabaseEntry = (UmaViewerMain.Instance.AbList.TryGetValue(array3[num2], out var value) ? value : null);
			AssetBundle assetBundle = ((umaDatabaseEntry == null) ? null : UmaAssetManager.LoadAssetBundle(umaDatabaseEntry, neverUnload: true));
			AnimationClip animationClip = assetBundle?.LoadAsset<AnimationClip>(fileName);
			clips[num2] = animationClip;
			Debug.LogWarning("[RaceExplorer] 载入动作 " + fileName + " entry=" + (umaDatabaseEntry != null) + " bundle=" + (assetBundle != null) + " clip=" + (animationClip != null) + ((animationClip != null) ? (" len=" + animationClip.length.ToString("F2")) : ""));
			if (!clips[num2])
			{
				Debug.LogWarning("[RaceExplorer] 缺少动作 " + array3[num2] + " entry=" + (umaDatabaseEntry != null));
			}
		}
		sourceClips[0] = clips[0] ?? clips[1];
		for (int num3 = 1; num3 < clips.Length && num3 < sourceClips.Length; num3++)
		{
			sourceClips[num3] = clips[num3];
		}
		Blend(0f);
		gait = -1;
		PushGait();
	}

	private void Blend(float dt)
	{
		float num = ((cap <= 0.01f) ? 0f : (multiplier / cap));
		int num2 = ((!(multiplier <= 0.01f)) ? ((num < 0.25f) ? 1 : ((num < 0.5f) ? 2 : ((!(num < 0.75f)) ? 4 : 3))) : 0);
		if (num2 != gait)
		{
			gait = num2;
			lastStep = -1;
			if (gait == 2 && footSource == null)
			{
				footSource = gameObject.AddComponent<AudioSource>();
			}
			PushGait();
		}
	}

	private void PushGait()
	{
		if ((bool)actor && gait >= 0 && gait < sourceClips.Length && (bool)sourceClips[gait])
		{
			actor.UmaAnimator.enabled = true;
			Animator umaAnimator = actor.UmaAnimator;
			umaAnimator.ResetTrigger("next");
			umaAnimator.ResetTrigger("next_s");
			umaAnimator.ResetTrigger("next_e");
			actor.OverrideController["clip_1"] = actor.OverrideController["clip_2"];
			actor.OverrideController["clip_2"] = sourceClips[gait];
			umaAnimator.Play("motion_1", 0, 0f);
			umaAnimator.SetTrigger("next");
		}
	}

	private void Start()
	{
		_cameraYaw = transform.eulerAngles.y;
	}

	private void ChangeView(int next)
	{
		if (next != view)
		{
			if (next == 2)
			{
				freePosition = _camera.transform.position;
			}
			view = next;
		}
	}

	private void OnGUI()
	{
		if (menu)
		{
			float num = Mathf.Min(Screen.width - 16, 430);
			GUILayout.BeginArea(new Rect(((float)Screen.width - num) / 2f, (Screen.height - 204) / 2, num, 204f), GUI.skin.box);
			GUIStyle style = new GUIStyle(GUI.skin.label)
			{
				font = UiFont.Get(),
				fontSize = 18
			};
			GUILayout.Label("赛场探索设置    Tab 关闭", style);
			GUILayout.Label($"跑速上限：{cap:F2} × 步速", style);
			cap = GUILayout.HorizontalSlider(cap, 1.5f, 12f);
			GUILayout.Space(14f);
			ChangeView(GUILayout.Toolbar(view, new string[3] { "第三人称", "第一人称", "自由视角" }, new GUIStyle(GUI.skin.button)
			{
				font = UiFont.Get(),
				fontSize = 17
			}));
			GUILayout.Label((view == 2) ? "右键转向，WASD 飞行，Q/E 升降" : "WASD 移动，Shift 加速，右键转向", style);
			GUILayout.EndArea();
		}
	}

	private void Update()
	{
		if (!actor || !actor.UmaAnimator)
		{
			return;
		}
		if (Input.GetKeyDown(KeyCode.Tab))
		{
			menu = !menu;
		}
		float deltaTime = Time.deltaTime;
		if (!menu && Input.GetMouseButton(1))
		{
			_cameraYaw += Input.GetAxis("Mouse X") * 3f;
			_cameraPitch = Mathf.Clamp(_cameraPitch - Input.GetAxis("Mouse Y") * 2f, -80f, 80f);
		}
		if (!menu)
		{
			_cameraDistance = Mathf.Clamp(_cameraDistance - Input.mouseScrollDelta.y * 0.5f, 2f, 14f);
		}
		Vector3 vector = (menu ? Vector3.zero : Vector3.ClampMagnitude(new Vector3(Input.GetAxisRaw("Horizontal"), 0f, Input.GetAxisRaw("Vertical")), 1f));
		bool flag = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
		Quaternion quaternion = Quaternion.Euler(0f, _cameraYaw, 0f);
		if (view == 2)
		{
			if (!menu)
			{
				freePosition += (Quaternion.Euler(_cameraPitch, _cameraYaw, 0f) * vector + Vector3.up * ((Input.GetKey(KeyCode.E) ? 1 : 0) - (Input.GetKey(KeyCode.Q) ? 1 : 0))) * Speed * ((!flag) ? 1 : 4) * deltaTime;
			}
			vector = Vector3.zero;
		}
		else
		{
			transform.rotation = Quaternion.RotateTowards(transform.rotation, quaternion, 540f * deltaTime);
			if ((bool)actor.TrackTarget)
			{
				actor.TrackTarget.position = transform.position + Vector3.up * actor.EyeHeight + quaternion * Vector3.forward * 10f;
			}
		}
		float num = vector.magnitude * (flag ? cap : 1f);
		float num2;
		if (num < multiplier)
		{
			num2 = 4f;
		}
		else
		{
			num2 = ((multiplier < 1f) ? 4f : 1f);
		}
		multiplier = Mathf.MoveTowards(multiplier, num, deltaTime * num2);
		if (vector.sqrMagnitude > 0.001f)
		{
			velocity = quaternion * vector.normalized;
		}
		if (!menu && view != 2 && multiplier > 0f && !PlaceOnGround(transform.position + velocity * (Speed * multiplier * deltaTime)))
		{
			multiplier = 0f;
		}
		Blend(deltaTime);
	}

	private void LateUpdate()
	{
		if ((bool)_camera)
		{
			Quaternion quaternion = Quaternion.Euler(_cameraPitch, _cameraYaw, 0f);
			Vector3 vector = (((bool)actor && (bool)actor.HeadBone) ? actor.HeadBone.transform.position : (base.transform.position + Vector3.up * 1.5f));
			Vector3 vector2 = base.transform.position + Vector3.up * 1.35f;
			Transform transform = _camera.transform;
			Vector3 position;
			if (view == 2)
			{
				position = freePosition;
			}
			else
			{
				position = ((view == 1) ? (vector + Quaternion.Euler(0f, _cameraYaw, 0f) * Vector3.forward * 0.28f) : (vector2 - quaternion * Vector3.forward * _cameraDistance));
			}
			transform.position = position;
			_camera.transform.rotation = quaternion;
			RaceStadiumExplorer raceStadiumExplorer = UnityEngine.Object.FindObjectOfType<RaceStadiumExplorer>();
			if ((bool)raceStadiumExplorer && (bool)raceStadiumExplorer.rainfall)
			{
				Vector3 position2 = _camera.transform.position;
				raceStadiumExplorer.rainfall.transform.position = position2;
				raceStadiumExplorer.rainfall.transform.rotation = Quaternion.identity;
			}
			if (!menu && view != 2)
			{
				TickSteps();
			}
		}
	}
}
