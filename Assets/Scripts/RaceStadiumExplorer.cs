using System;

using System.Collections;

using System.Collections.Generic;

using System.Data;

using System.IO;

using System.Linq;

using System.Text.RegularExpressions;

using Gallop;

using Gallop.Live;

using Newtonsoft.Json.Linq;

using TMPro;

using UnityEngine;

using UnityEngine.Events;

using UnityEngine.SceneManagement;

using UnityEngine.UI;



public sealed class RaceStadiumExplorer : MonoBehaviour

{

	private sealed class RaceVariant

	{

		public int Track;



		public int Course;



		public int Season;



		public int Weather;



		public int Time;



		public UmaDatabaseEntry Entry;



		public List<UmaDatabaseEntry> Parts = new List<UmaDatabaseEntry>();



		public List<UmaDatabaseEntry> Events = new List<UmaDatabaseEntry>();



		public string Label;

	}



	private static readonly Regex PartName = new Regex("^3d/env/race/race(?<track>[0-9]{5})/race\\k<track>_(?<group>[0-7])000/pfb_env_race\\k<track>_\\k<group>(?<id>[0-9]{3})_(?<suffix>[0-9]{3})$", RegexOptions.IgnoreCase | RegexOptions.Compiled);



	private static RaceStadiumExplorer _instance;



	private readonly List<RaceVariant> _variants = new List<RaceVariant>();



	private readonly List<UmaDatabaseEntry> _textureEntries = new List<UmaDatabaseEntry>();



	private GameObject _panel;



	private GameObject _launcher;



	private Scene raceScene;



	private Scene viewerScene;



	private readonly List<GameObject> pausedRoots = new List<GameObject>();



	private Camera raceCamera;



	private Transform skyDome;



	internal GameObject rainfall;



	private GameObject _world;



	private UmaContainerCharacter _actor;



	private UmaContainerCharacter _previousActor;



	private CharaEntry _previousCharacter;



	private string _previousCostumeId;



	private Vector3 _previousCameraPosition;



	private Quaternion _previousCameraRotation;



	private Dropdown _trackDropdown;
	private RaceChoiceGrid _trackGrid;
	private RaceChoiceGrid _seasonGrid;
	private RaceChoiceGrid _timeGrid;
	private RaceChoiceGrid _weatherGrid;
	private RectTransform _trackRow;
	private RectTransform _seasonRow;
	private RectTransform _timeRow;
	private RectTransform _weatherRow;






	private Dropdown _weatherDropdown;






	private Dropdown _eventDropdown;



	private Dropdown goalDropdown;



	private List<DataRow> goalRows;



	private readonly List<(int ground, int gate, int flower)> goalOptions = new List<(int, int, int)>();






	private Dropdown _costumeDropdown;
	private RectTransform _characterButtonRow;
	private Text _characterLabel;
	private RaceCharacterPicker _characterPicker;
	private int _characterIndex;



	private Text _status;



	private bool _busy;



	private bool _leftHeld;



	private static readonly int DirtRateId = Shader.PropertyToID("_DirtRate");



	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]

	private static void Install()

	{

		if (!(_instance != null))

		{

			GameObject gameObject = new GameObject("RaceStadiumExplorer");

			UnityEngine.Object.DontDestroyOnLoad(gameObject);

			_instance = gameObject.AddComponent<RaceStadiumExplorer>();

		}

	}



	private void Start()

	{

		StartCoroutine(WaitForViewer());

		SceneManager.sceneLoaded += OnSceneLoaded;

	}



	private void OnDestroy()

	{

		SceneManager.sceneLoaded -= OnSceneLoaded;

	}



	private void OnSceneLoaded(Scene scene, LoadSceneMode mode)

	{

		if (!(_world != null))

		{

			StartCoroutine(RebindCanvasAfterSceneLoad());

		}

	}



	private IEnumerator RebindCanvasAfterSceneLoad()

	{

		yield return null;

		Canvas canvas = UnityEngine.Object.FindObjectOfType<Canvas>();

		if (!(canvas == null) && (!(_launcher != null) || !(_launcher.transform.root == canvas.transform.root)))

		{

			if (_launcher != null)

			{

				UnityEngine.Object.Destroy(_launcher);

			}

			if (_panel != null)

			{

				UnityEngine.Object.Destroy(_panel);

			}

			_launcher = null;

			_panel = null;

			yield return WaitForViewer();

		}

	}



	private IEnumerator WaitForViewer()

	{

		while (UmaViewerMain.Instance == null || !UmaViewerMain.Instance.IsInitialized || UmaViewerUI.Instance == null || UmaViewerMain.Instance.AbList == null)

		{

			yield return null;

		}

		BuildVariantIndex();

		BuildPanel();

		if (_variants.Count == 0)

		{

			SetStatus("未找到赛场资源；请先确认本地数据库/资源索引包含 3d/env/race");

			_panel.SetActive(value: false);

		}

		Debug.LogWarning($"[RaceExplorer] 发现 {_variants.Count} 个赛场环境变体，纹理依赖 {_textureEntries.Count} 个");

	}



	private void BuildVariantIndex()

	{

		_variants.Clear();

		_textureEntries.Clear();

		Dictionary<string, UmaDatabaseEntry> abList = UmaViewerMain.Instance.AbList;

		List<(int, int, UmaDatabaseEntry)> list = new List<(int, int, UmaDatabaseEntry)>();

		Dictionary<int, List<(int, int, int, UmaDatabaseEntry)>> dictionary = new Dictionary<int, List<(int, int, int, UmaDatabaseEntry)>>();

		foreach (KeyValuePair<string, UmaDatabaseEntry> item in abList)

		{

			Match match = PartName.Match(item.Key);

			if (match.Success)

			{

				int num = Parse(match.Groups["track"].Value);

				int num2 = Parse(match.Groups["group"].Value);

				int num3 = Parse(match.Groups["id"].Value);

				int num4 = Parse(match.Groups["suffix"].Value);

				if (!dictionary.TryGetValue(num, out var value))

				{

					value = (dictionary[num] = new List<(int, int, int, UmaDatabaseEntry)>());

				}

				value.Add((num2, num3, num4, item.Value));

				if (num2 == 0 && num3 == 0 && num4 == 2)

				{

					list.Add((num, 0, item.Value));

				}

			}

		}

		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

		foreach (var item2 in list)

		{

			string text = $"3d/env/race/race{item2.Item1:D5}/race{item2.Item1:D5}_0000/textures/";

			string text2 = $"tex_env_race{item2.Item1:D5}_0000_";

			string profilePrefix = $"ast_race{item2.Item1:D5}_";

			List<string> list3 = (from prop in RaceCourseEnvironment.Profiles.Properties()

				where prop.Name.StartsWith(profilePrefix, StringComparison.Ordinal)

				select prop.Name.Substring(profilePrefix.Length)).ToList();

			if (list3.Count == 0)

			{

				list3.Add("112");

			}

			foreach (string item3 in list3)

			{

				int num5 = item3[0] - 48;

				int num6 = item3[1] - 48;

				int num7 = item3[2] - 48;

				RaceVariant raceVariant = new RaceVariant();

				raceVariant.Track = item2.Item1;

				raceVariant.Course = 0;

				raceVariant.Season = num5;

				raceVariant.Weather = num6;

				raceVariant.Time = num7;

				raceVariant.Entry = item2.Item3;

				raceVariant.Label = TrackName(item2.Item1) + " / " + SeasonName(num5) + " / " + WeatherName(num6) + " / " + TimeName(num7);

				RaceVariant raceVariant2 = raceVariant;

				if (dictionary.TryGetValue(item2.Item1, out var value2))

				{

					foreach (IGrouping<(int, int), (int, int, int, UmaDatabaseEntry)> item4 in value2.Where(((int group, int id, int suffix, UmaDatabaseEntry entry) x) => (x.group <= 1 || x.group == 6) && (x.group != 0 || x.id != 0)).GroupBy(((int group, int id, int suffix, UmaDatabaseEntry entry) x) => (group: x.group, id: x.id)))

					{

						int climateId = Parse(item3);

						(int, int, int, UmaDatabaseEntry) tuple = item4.FirstOrDefault(((int group, int id, int suffix, UmaDatabaseEntry entry) x) => x.suffix == climateId);

						if (tuple.Item4 == null)

						{

							tuple = item4.FirstOrDefault(((int group, int id, int suffix, UmaDatabaseEntry entry) x) => x.suffix == 0);

						}

						if (tuple.Item4 == null)

						{

							tuple = item4.OrderBy(((int group, int id, int suffix, UmaDatabaseEntry entry) x) => x.suffix).First();

						}

						raceVariant2.Parts.Add(tuple.Item4);

					}

					raceVariant2.Events = value2.Where(((int group, int id, int suffix, UmaDatabaseEntry entry) x) => x.group == 7).OrderBy(((int group, int id, int suffix, UmaDatabaseEntry entry) x) => x.id).ThenBy(((int group, int id, int suffix, UmaDatabaseEntry entry) x) => x.suffix)

						.Select(((int group, int id, int suffix, UmaDatabaseEntry entry) x) => x.entry)

						.ToList();

				}

				_variants.Add(raceVariant2);

				string[] array = new string[5] { "_base00", "_turf00", "_turf00_sub", "_dirt00", "_dirt00_sub" };

				foreach (string text3 in array)

				{

					string text4 = text + text2 + item3 + text3;

					if (abList.TryGetValue(text4, out var value3) && hashSet.Add(text4))

					{

						_textureEntries.Add(value3);

					}

				}

			}

		}

		_variants.Sort((RaceVariant a, RaceVariant b) =>

		{

			int num9 = a.Track.CompareTo(b.Track);

			if (num9 != 0)

			{

				return num9;

			}

			int num10 = a.Season.CompareTo(b.Season);

			if (num10 != 0)

			{

				return num10;

			}

			int num11 = a.Weather.CompareTo(b.Weather);

			return (num11 == 0) ? a.Time.CompareTo(b.Time) : num11;

		});

	}



	private static string TrackName(int id)
	{
		string text = ((Config.Instance.Language == Language.Cn) ? LocalizeTables.GetTrackName(id) : null);
		if (string.IsNullOrEmpty(text))
		{
			text = UmaDatabaseController.Instance.ReadTrackName(id);
		}

		// Names only, so the grid cells stay narrow. The one track with no
		// localised entry keeps its id, which is the only thing identifying it.
		if (!string.IsNullOrEmpty(text))
			return text;
		return $"赛场 {id}";
	}

	private static int Parse(string value)

	{

		int.TryParse(value, out var result);

		return result;

	}



	private static void Stretch(RectTransform rect, float left, float bottom, float right, float top)

	{

		rect.anchorMin = Vector2.zero;

		rect.anchorMax = Vector2.one;

		rect.offsetMin = new Vector2(left, bottom);

		rect.offsetMax = new Vector2(0f - right, 0f - top);

	}



	private static void Caption(Transform control, string value)

	{

		TMP_Text componentInChildren = control.GetComponentInChildren<TMP_Text>(includeInactive: true);

		if ((bool)componentInChildren)

		{

			componentInChildren.text = value;

		}

		Text componentInChildren2 = control.GetComponentInChildren<Text>(includeInactive: true);

		if ((bool)componentInChildren2)

		{

			componentInChildren2.text = value;

		}

	}



	private Button NavigationButton(Button source, string caption, UnityAction click)

	{

		Button button = UnityEngine.Object.Instantiate(source, source.transform.parent);

		button.transform.SetSiblingIndex(source.transform.GetSiblingIndex() + 1);

		button.name = caption;

		button.interactable = true;

		button.onClick = new Button.ButtonClickedEvent();

		button.onClick.AddListener(click);

		Caption(button.transform, caption);

		return button;

	}



	private void BuildPanel()

	{

		UmaViewerUI ui = UmaViewerUI.Instance;

		JukeboxSelectionView jukeboxPanel = ui.JukeboxPanel;

		Canvas rootCanvas = ui.canvasScaler.GetComponent<Canvas>().rootCanvas;

		_panel = new GameObject("RaceExplorerDialog", typeof(RectTransform), typeof(Image));

		_panel.transform.SetParent(rootCanvas.transform, worldPositionStays: false);

		Stretch((RectTransform)_panel.transform, 0f, 0f, 0f, 0f);

		_panel.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.35f);

		_panel.SetActive(value: false);

		_launcher = NavigationButton(ui.JukeboxButton, "赛场探索", () =>

		{

			_panel.transform.SetAsLastSibling();

			_panel.SetActive(value: true);

		}).gameObject;

		JukeboxSelectionView window = UnityEngine.Object.Instantiate(jukeboxPanel, _panel.transform);

		RectTransform rectTransform = (RectTransform)window.transform;

		rectTransform.anchorMin = new Vector2(0.21f, 0.12f);

		rectTransform.anchorMax = new Vector2(0.79f, 0.86f);

		Vector2 offsetMin = (rectTransform.offsetMax = Vector2.zero);

		rectTransform.offsetMin = offsetMin;

		Transform transform = rectTransform.Find("Title_BG");

		Button component = rectTransform.Find("PlayButtton").GetComponent<Button>();

		ScrollRect songList = window.SongList;

		foreach (Transform item in rectTransform)

		{

			item.gameObject.SetActive(item == transform || item == component.transform || item == window.CloseButton.transform || item == songList.transform);

		}

		Caption(transform, "比赛赛场探索");

		Caption(component.transform, "进入赛场");

		component.onClick = new Button.ButtonClickedEvent();

		component.onClick.AddListener(LoadSelected);

		window.CloseButton.onClick = new Button.ButtonClickedEvent();

		window.CloseButton.onClick.AddListener(() =>

		{

			_panel.SetActive(value: false);

		});

		window.gameObject.SetActive(value: true);

		Stretch((RectTransform)songList.transform, 20f, 84f, 20f, 64f);

		songList.horizontal = false;

		songList.vertical = true;

		songList.scrollSensitivity = 32f;

		RectTransform content = songList.content;

		foreach (Transform item2 in content)

		{

			item2.gameObject.SetActive(value: false);

		}

		GridLayoutGroup component2 = content.GetComponent<GridLayoutGroup>();

		if ((bool)component2)

		{

			component2.enabled = false;

		}

		ContentSizeFitter component3 = content.GetComponent<ContentSizeFitter>();

		if ((bool)component3)

		{

			component3.enabled = false;

		}

		content.anchorMin = new Vector2(0f, 1f);

		content.anchorMax = Vector2.one;

		content.pivot = new Vector2(0.5f, 1f);

		content.anchoredPosition = Vector2.zero;

		// Vertical cursor in layout units. Grids occupy several rows, so each block
		// advances the cursor by its real height instead of a fixed stride.
		float cursor = 0f;

		// All four environment pickers use the same grid form so the panel reads
				// consistently; the option counts are passed in for correct row heights.
				var trackLabels = _variants.Select((RaceVariant x) => x.Track).Distinct().Select(TrackName).ToList();
				var seasonLabels = new List<string> { "自动", "春", "夏", "秋", "冬", "樱" };
				var weatherLabels = new List<string> { "自动", "晴", "阴", "雨", "雪" };
				var timeLabels = new List<string> { "自动", "早晨", "白天", "傍晚", "夜晚" };

				_trackRow = GridRow("赛场", 4, trackLabels.Count, out _trackGrid);
				_seasonRow = GridRow("季节", 6, seasonLabels.Count, out _seasonGrid);
				_weatherRow = GridRow("天气", 5, weatherLabels.Count, out _weatherGrid);
				_timeRow = GridRow("时间", 5, timeLabels.Count, out _timeGrid);

		_eventDropdown = Choice("赛场事件");

		goalDropdown = Choice("终点标");

		_characterButtonRow = ActorRow("角色");

		_costumeDropdown = Choice("服装");

		content.sizeDelta = new Vector2(0f, cursor + 24f);

		_status = UnityEngine.Object.Instantiate(window.SelectedInfo, rectTransform);

		_status.gameObject.SetActive(value: true);

		_status.text = string.Empty;

		_status.font = UiFont.Get();

		_status.fontSize = 16;

		_status.alignment = TextAnchor.MiddleLeft;

		_status.rectTransform.anchorMin = Vector2.zero;

		_status.rectTransform.anchorMax = new Vector2(0.3f, 0f);

		_status.rectTransform.pivot = Vector2.zero;

		_status.rectTransform.offsetMin = new Vector2(18f, 8f);

		_status.rectTransform.offsetMax = new Vector2(0f, 72f);

		_status.raycastTarget = false;

		_trackGrid.SetOptions(trackLabels);
				_seasonGrid.SetOptions(seasonLabels);
				_weatherGrid.SetOptions(weatherLabels);
				_timeGrid.SetOptions(timeLabels);

				RefreshGoals(0);

				_trackGrid.Changed += _ => { RefreshGoals(_); RefreshEvents(_); };
				RefreshEvents(0);
				_seasonGrid.Changed += _ => RefreshEvents(_);
				_weatherGrid.Changed += _ => RefreshEvents(_);
				_timeGrid.Changed += _ => RefreshEvents(_);

		RefreshCharacterLabel();

		RefreshCostumes(0);


		// A labelled block that holds a grid of exclusive buttons. Height grows with
		// the option count so the venue list (17 entries, 4 per row) keeps its
		// rows inside the scroll content instead of overlapping the next field.

		RectTransform GridRow(string label, int columns, int optionCount, out RaceChoiceGrid grid)
		{
			float height = GridHeight(optionCount, columns);
			var holder = new GameObject(label + "Row", typeof(RectTransform)).GetComponent<RectTransform>();
			holder.SetParent(content, worldPositionStays: false);
			holder.anchorMin = new Vector2(0f, 1f);
			holder.anchorMax = new Vector2(1f, 1f);
			holder.pivot = new Vector2(0.5f, 1f);
			holder.sizeDelta = new Vector2(-32f, height);
			holder.anchoredPosition = new Vector2(0f, -cursor);
			cursor += height;

			var caption = UnityEngine.Object.Instantiate(window.SelectedInfo, holder);
			caption.gameObject.SetActive(value: true);
			caption.text = label;
			caption.font = UiFont.Get();
			caption.fontSize = 22;
			caption.alignment = TextAnchor.MiddleLeft;
			Stretch(caption.rectTransform, 8f, 0f, 0f, 0f);
			caption.rectTransform.anchorMax = new Vector2(0.3f, 1f);

			var gridObject = new GameObject(label + "Grid", typeof(RectTransform));
			var gridRect = (RectTransform)gridObject.transform;
			gridRect.SetParent(holder, false);
			// The cells start where the caption ends: the caption occupies the left
						// 30%, so anchoring at 0 made the whole grid slide under it and read as
						// left-aligned. Small right margin keeps the block clear of the scrollbar.
						gridRect.anchorMin = new Vector2(0.3f, 0f);
						gridRect.anchorMax = Vector2.one;
						gridRect.offsetMin = new Vector2(0f, 6f);
						gridRect.offsetMax = new Vector2(-14f, -34f);

						grid = gridObject.AddComponent<RaceChoiceGrid>();
						grid.Configure(columns, 40f, UiFont.Get(), 15);
						gridObject.SetActive(value: true);
						return holder;
		}

		// The character is picked from a panel that slides in from the left, the way
		// the gacha and Live screens present their cast, rather than scrolling a
		// dropdown. The row only shows the current pick.
		RectTransform ActorRow(string label)
		{
			var holder = new GameObject(label + "Row", typeof(RectTransform)).GetComponent<RectTransform>();
			holder.SetParent(content, worldPositionStays: false);
			holder.anchorMin = new Vector2(0f, 1f);
			holder.anchorMax = new Vector2(1f, 1f);
			holder.pivot = new Vector2(0.5f, 1f);
			holder.sizeDelta = new Vector2(-32f, 68f);
			holder.anchoredPosition = new Vector2(0f, -cursor);
			cursor += 68f;

			var caption = UnityEngine.Object.Instantiate(window.SelectedInfo, holder);
			caption.gameObject.SetActive(value: true);
			caption.text = label;
			caption.font = UiFont.Get();
			caption.fontSize = 22;
			caption.alignment = TextAnchor.MiddleLeft;
			Stretch(caption.rectTransform, 8f, 0f, 0f, 0f);
			caption.rectTransform.anchorMax = new Vector2(0.3f, 1f);

			var buttonObject = new GameObject("Picker", typeof(RectTransform), typeof(Image), typeof(Button));
			var buttonRect = (RectTransform)buttonObject.transform;
			buttonRect.SetParent(holder, false);
			buttonRect.anchorMin = new Vector2(0.3f, 0f);
			buttonRect.anchorMax = new Vector2(1f, 1f);
			buttonRect.offsetMin = new Vector2(0f, 10f);
			buttonRect.offsetMax = new Vector2(-14f, -10f);

			var background = buttonObject.GetComponent<Image>();
			background.color = new Color(1f, 1f, 1f, 0.92f);
			var button = buttonObject.GetComponent<Button>();
			button.targetGraphic = background;
			button.onClick.AddListener(() =>
			{
				if (_characterPicker == null) BuildCharacterPicker();
				_characterPicker.Toggle();
			});

			var current = new GameObject("Current", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
			current.transform.SetParent(buttonObject.transform, false);
			current.font = UiFont.Get();
			current.fontSize = 18;
			current.color = new Color(0.16f, 0.16f, 0.16f, 1f);
			current.alignment = TextAnchor.MiddleCenter;
			current.raycastTarget = false;
			var currentRect = (RectTransform)current.transform;
			currentRect.anchorMin = Vector2.zero;
			currentRect.anchorMax = Vector2.one;
			currentRect.offsetMin = new Vector2(8f, 0f);
			currentRect.offsetMax = new Vector2(-8f, 0f);
			_characterLabel = current;
			RefreshCharacterLabel();

			return holder;
		}

		Dropdown Choice(string label)

		{

			RectTransform component4 = new GameObject(label, typeof(RectTransform)).GetComponent<RectTransform>();

			component4.SetParent(content, worldPositionStays: false);

			component4.anchorMin = new Vector2(0f, 1f);

			component4.anchorMax = Vector2.one;

			component4.pivot = new Vector2(0.5f, 1f);

			component4.sizeDelta = new Vector2(-32f, 68f);

			component4.anchoredPosition = new Vector2(0f, -cursor);
			cursor += 68f;

			Text text = UnityEngine.Object.Instantiate(window.SelectedInfo, component4);

			text.gameObject.SetActive(value: true);

			text.text = label;

			text.font = UiFont.Get();

			text.fontSize = 22;

			text.alignment = TextAnchor.MiddleLeft;

			Stretch(text.rectTransform, 8f, 0f, 0f, 0f);

			text.rectTransform.anchorMax = new Vector2(0.3f, 1f);

			Dropdown dropdown = UnityEngine.Object.Instantiate(ui.LiveSelectPannel.transform.Find("LiveMode").GetComponent<Dropdown>(), component4);

			dropdown.onValueChanged = new Dropdown.DropdownEvent();

			Text captionText = dropdown.captionText;

			Font font = (dropdown.itemText.font = UiFont.Get());

			captionText.font = font;

			Text itemText = dropdown.itemText;

			itemText.color = new Color(0.16f, 0.16f, 0.16f, 1f);

			itemText.resizeTextForBestFit = true;

			itemText.resizeTextMinSize = 12;

			itemText.resizeTextMaxSize = 22;

			itemText.horizontalOverflow = HorizontalWrapMode.Overflow;

			itemText.verticalOverflow = VerticalWrapMode.Overflow;

			itemText.raycastTarget = false;

			dropdown.template.gameObject.AddComponent<RaceDropdownPopup>();

			Stretch((RectTransform)dropdown.transform, 0f, 10f, 4f, 10f);

			((RectTransform)dropdown.transform).anchorMin = new Vector2(0.3f, 0f);

			dropdown.gameObject.SetActive(value: true);

			return dropdown;

		}

	}



	/// <summary>
		/// Builds the roster dialog from the project's own character row widget
		/// (LiveSelectPrefab / LiveCharacterSelect), so picking a character behaves the
		/// same as on the Live and gacha screens instead of a bespoke list.
		/// </summary>
		private void BuildCharacterPicker()
		{
			_characterPicker = _panel.AddComponent<RaceCharacterPicker>();
			_characterPicker.Build((RectTransform)_panel.transform, UmaViewerUI.Instance.LiveSelectPrefab, chosen =>
			{
				var chars = UmaViewerMain.Instance.Characters.Where(x => x != null && !x.IsMob).OrderBy(x => x.Id).ToList();
				_characterIndex = Mathf.Max(0, chars.IndexOf(chosen));
				RefreshCharacterLabel();
				RefreshCostumes(_characterIndex);
			});
		}

		private void RefreshCharacterLabel()
		{
			if (!_characterLabel) return;
			var chars = UmaViewerMain.Instance.Characters.Where(x => x != null && !x.IsMob).OrderBy(x => x.Id).ToList();
			if (chars.Count == 0)
			{
				_characterLabel.text = "无可用角色";
				return;
			}
			_characterIndex = Mathf.Clamp(_characterIndex, 0, chars.Count - 1);
			_characterLabel.text = $"{chars[_characterIndex].Id} {chars[_characterIndex].GetName()}";
		}

		/// <summary>
		/// Height a grid needs for a given option count: a caption strip plus one
		/// 44px row per <paramref name="columns"/> options, with the 8px gaps.
		/// </summary>
	private static float GridHeight(int optionCount, int columns)
	{
		int rows = Mathf.Max(1, Mathf.CeilToInt(optionCount / (float)Mathf.Max(1, columns)));
		return 34f + rows * 48f + 8f;
	}

	private static void SetOptions(Dropdown dropdown, List<string> options)

	{

		dropdown.ClearOptions();

		dropdown.AddOptions((options.Count == 0) ? new List<string> { "无可用项" } : options);

	}



	private static string GoalPath(int track, int group, int id, int suffix)

	{

		return $"3d/env/race/race{track:D5}/race{track:D5}_{group}000/pfb_env_race{track:D5}_{group}{id:D3}_{suffix:D3}";

	}



	private void RefreshGoals(int index)

	{

		if (goalRows == null)

		{

			goalRows = UmaDatabaseController.Instance.ReadRaceGoals();

		}

		int num = _variants.Select((RaceVariant v) => v.Track).Distinct().ElementAtOrDefault(index);

		List<string> list = new List<string> { "马场默认" };

		goalOptions.Clear();

		goalOptions.Add((0, 0, 0));

		foreach (DataRow goalRow in goalRows)

		{

			if (Convert.ToInt32(goalRow["race_track_id"]) == num)

			{

				int num2 = Convert.ToInt32(goalRow["ground"]);

				int num3 = Convert.ToInt32(goalRow["goal_gate"]);

				int item = Convert.ToInt32(goalRow["goal_flower"]);

				(int, int, int) item2 = (num2, num3, item);

				if (!goalOptions.Contains(item2) && UmaViewerMain.Instance.AbList.ContainsKey(GoalPath(num, (num2 == 1) ? 2 : 3, num3, 0)))

				{

					goalOptions.Add(item2);

					string text = ((Config.Instance.Language == Language.Cn) ? LocalizeTables.GetRaceTitle(Convert.ToInt32(goalRow["thumbnail_id"])) : null);

					list.Add("G1 · " + (text ?? Convert.ToString(goalRow["text"])));

				}

			}

		}

		SetOptions(goalDropdown, list);

		goalDropdown.SetValueWithoutNotify(0);

		goalDropdown.interactable = list.Count > 1;

	}



	private void RefreshEvents(int _)

	{

		if (_eventDropdown == null)

		{

			return;

		}

		RaceVariant raceVariant = SelectVariant();

		List<string> list = new List<string> { "不加载额外事件" };

		if (raceVariant != null)

		{

			list.AddRange(raceVariant.Events.Select((UmaDatabaseEntry entry) => Path.GetFileNameWithoutExtension(entry.Name)));

		}

		SetOptions(_eventDropdown, list);

	}



	private void RefreshCostumes(int index)

	{

		if (_costumeDropdown == null || UmaViewerMain.Instance == null)

		{

			return;

		}

		List<CharaEntry> list = UmaViewerMain.Instance.Characters.Where((CharaEntry x) => x != null && !x.IsMob).ToList();

		if (index >= 0 && index < list.Count)

		{

			int charaId = list[index].Id;

			SetOptions(_costumeDropdown, (from x in UmaViewerMain.Instance.Costumes

				where x != null && x.CharaId == charaId

				select x.DressName).ToList());

		}

	}



	private void LoadSelected()

	{

		if (_busy || _variants.Count == 0)

		{

			return;

		}

		RaceVariant variant = SelectVariant();

		if (variant == null)

		{

			SetStatus("没有匹配的赛场环境变体");

			return;

		}

		List<CharaEntry> chars = UmaViewerMain.Instance.Characters.Where((CharaEntry x) => x != null && !x.IsMob).ToList();

		if (chars.Count == 0)

		{

			SetStatus("没有可用角色");

			return;

		}

		int charIndex = Mathf.Clamp(_characterIndex, 0, chars.Count - 1);

		List<CostumeEntry> list = UmaViewerMain.Instance.Costumes.Where((CostumeEntry x) => x != null && x.CharaId == chars[charIndex].Id).ToList();

		if (list.Count == 0)

		{

			SetStatus("该角色没有可用服装");

			return;

		}

		CostumeEntry costumeEntry = list[Mathf.Clamp(_costumeDropdown.value, 0, list.Count - 1)];

		Camera main = Camera.main;

		if (main != null)

		{

			_previousCameraPosition = main.transform.position;

			_previousCameraRotation = main.transform.rotation;

		}

		_previousActor = UmaViewerBuilder.Instance.CurrentUMAContainer;

		_previousCharacter = ((_previousActor != null) ? _previousActor.CharaEntry : null);

		_previousCostumeId = ((_previousActor != null) ? _previousActor.VarCostumeIdLong : null);

		List<UmaDatabaseEntry> preload = new List<UmaDatabaseEntry> { variant.Entry };

		preload.AddRange(variant.Parts.Where((UmaDatabaseEntry x) => x != null && !preload.Contains(x)));

		List<UmaDatabaseEntry> selectedEvents = new List<UmaDatabaseEntry>();

		if (_eventDropdown.value > 0 && _eventDropdown.value - 1 < variant.Events.Count)

		{

			UmaDatabaseEntry umaDatabaseEntry = variant.Events[_eventDropdown.value - 1];

			if (umaDatabaseEntry != null)

			{

				selectedEvents.Add(umaDatabaseEntry);

				if (!preload.Contains(umaDatabaseEntry))

				{

					preload.Add(umaDatabaseEntry);

				}

			}

		}

		UmaViewerMain main2 = UmaViewerMain.Instance;

		CharaEntry character = chars[charIndex];

		string modelId = costumeEntry.BodyTypeSub.ToString("D2");

		string text = $"bdy{character.Id}_{modelId}";

		string bodyFolder = UmaDatabaseController.BodyPath + text + "/";

		if (!main2.AbList.ContainsKey(bodyFolder + "pfb_" + text))

		{

			SetStatus("找不到身体模型 " + text);

			return;

		}

		if (UmaAssetManager.LoadCoroutine != null)

		{

			SetStatus("资源正在加载，请稍后再试");

			return;

		}

		string headFolder = UmaDatabaseController.HeadPath + $"chr{character.Id}_";

		string tailFolder = UmaViewerUI.Instance.getCharaTailPath(character);

		preload.AddRange(main2.AbChara.Where((UmaDatabaseEntry e) => e.Name.StartsWith(bodyFolder) || e.Name.StartsWith(headFolder) || (!string.IsNullOrEmpty(tailFolder) && e.Name.StartsWith(tailFolder))));

		string[] array = new string[2]

		{

			"3d/animator/drivenkeylocator",

			$"3d/motion/event/body/chara/chr{character.Id}_00/anm_eve_chr{character.Id}_00_idle01_loop"

		};

		foreach (string key in array)

		{

			if (main2.AbList.TryGetValue(key, out var value))

			{

				preload.Add(value);

			}

		}

		array = RaceExplorerActorController.MotionPaths;

		foreach (string text2 in array)

		{

			bool flag = main2.AbList.TryGetValue(text2, out var value2);

			Debug.LogWarning("[RaceExplorer] 动作查表 " + text2 + " 命中=" + flag + (flag ? (" type=" + value2.Type) : ""));

			if (flag)

			{

				preload.Add(value2);

			}

		}

		array = new string[2] { ".acb", ".awb" };

		foreach (string text3 in array)

		{

			if (main2.AbList.TryGetValue("sound/s/snd_sfx_race_000" + text3, out var value3))

			{

				preload.Add(value3);

			}

		}

		JToken jToken = RaceCourseEnvironment.Profile(variant.Track, variant.Season, variant.Weather, variant.Time);

		if (jToken != null)

		{

			AddVisual(RaceCourseEnvironment.SkyPath(jToken));

			Debug.LogWarning(string.Format("[RaceExplorer] 天气配置 w={0} effect={1} attached={2}", variant.Weather, (string?)jToken["effect"], (string?)jToken["attached"]));

			array = new string[2] { "effect", "attached" };

			foreach (string key2 in array)

			{

				string value4 = (string?)jToken[key2];

				if (string.IsNullOrEmpty(value4))

				{

					continue;

				}

				string[] array2 = RaceCourseEnvironment.EffectPaths(value4);

				foreach (string text4 in array2)

				{

					if (main2.AbList.ContainsKey(text4))

					{

						AddVisual(text4);

						break;

					}

				}

			}

		}

		(int, int, int) tuple = goalOptions[goalDropdown.value];

		Dictionary<string, UmaDatabaseEntry> goals = new Dictionary<string, UmaDatabaseEntry>();

		int[] array3 = new int[2] { 1, 2 };

		foreach (int num3 in array3)

		{

			bool flag2 = num3 == 1;

			string text5 = (flag2 ? "turf" : "dirt");

			int id = ((tuple.Item1 == num3) ? tuple.Item2 : 0);

			int num4 = ((tuple.Item1 == num3) ? tuple.Item3 : 0);

			Register("pos_goal_" + text5, flag2 ? 2 : 3, id, new int[1]);

			Register("pos_goal_flower_" + text5, flag2 ? 4 : 5, num4, new int[2]

			{

				(num4 == 0) ? (variant.Season * 100) : 0,

				0

			});

		}

		Dictionary<string, UmaDatabaseEntry> textures = new Dictionary<string, UmaDatabaseEntry>();

		string text6 = $"3d/env/race/race{variant.Track:D5}/race{variant.Track:D5}_0000/textures/tex_env_race{variant.Track:D5}_0000_";

		array = new string[5] { "base00", "turf00", "turf00_sub", "dirt00", "dirt00_sub" };

		foreach (string text7 in array)

		{

			string[] array2 = new string[3]

			{

				$"{variant.Season}{variant.Weather}{variant.Time}",

				$"{variant.Season}12",

				"112"

			};

			foreach (string text8 in array2)

			{

				if (main2.AbList.TryGetValue(text6 + text8 + "_" + text7, out var value5))

				{

					textures.Add(text7, value5);

					preload.Add(value5);

					break;

				}

			}

		}

		_busy = true;

		SetStatus($"正在预载赛场组合（{preload.Count} 个资源包）…");

		UmaAssetManager.PreLoadAndRun(preload, () =>

		{

			StartCoroutine(FinishLoad(variant, character, modelId, selectedEvents, textures, goals));

		});

		void AddVisual(string path)

		{

			if (!string.IsNullOrEmpty(path) && main2.AbList.TryGetValue(path, out var value6))

			{

				selectedEvents.Add(value6);

				preload.Add(value6);

			}

		}

		void Register(string anchor, int group, int id2, int[] suffixes)

		{

			foreach (int suffix in suffixes)

			{

				if (main2.AbList.TryGetValue(GoalPath(variant.Track, group, id2, suffix), out var value6))

				{

					goals.Add(anchor, value6);

					preload.Add(value6);

					break;

				}

			}

		}

	}



	private RaceVariant SelectVariant()

	{

		if (_variants.Count == 0)

		{

			return null;

		}

		int index = Mathf.Clamp(_trackGrid.Value, 0, _variants.Select((RaceVariant x) => x.Track).Distinct().Count() - 1);

		int track = _variants.Select((RaceVariant x) => x.Track).Distinct().ElementAt(index);

		int season = _seasonGrid.Value;

		int weather = _weatherGrid.Value;

		int time = _timeGrid.Value;

		return _variants.FirstOrDefault((RaceVariant x) => x.Track == track && (season == 0 || x.Season == season) && (weather == 0 || x.Weather == weather) && (time == 0 || x.Time == time));

	}



	private IEnumerator FinishLoad(RaceVariant variant, CharaEntry character, string modelId, List<UmaDatabaseEntry> selectedEvents, Dictionary<string, UmaDatabaseEntry> textures, Dictionary<string, UmaDatabaseEntry> goals)

	{

		if (_world != null)

		{

			UnityEngine.Object.Destroy(_world);

		}

		if (UmaViewerBuilder.Instance.CurrentUMAContainer != null)

		{

			UmaViewerBuilder.Instance.UnloadUma();

		}

		if (UmaViewerBuilder.Instance.CurrentOtherContainer != null)

		{

			UmaViewerBuilder.Instance.UnloadProp();

		}

		_world = new GameObject("RaceStadium_" + variant.Track);

		List<UmaDatabaseEntry> list = new List<UmaDatabaseEntry>();

		list.Add(variant.Entry);

		list.AddRange(variant.Parts);

		list.AddRange(selectedEvents);

		foreach (UmaDatabaseEntry item in list.Distinct())

		{

			AssetBundle assetBundle = UmaAssetManager.Get(item);

			if (assetBundle == null)

			{

				assetBundle = UmaAssetManager.LoadAssetBundle(item, neverUnload: true);

			}

			string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(item.Name);

			GameObject gameObject = ((assetBundle == null) ? null : assetBundle.LoadAsset<GameObject>(fileNameWithoutExtension));

			if (gameObject == null && assetBundle != null)

			{

				gameObject = assetBundle.LoadAllAssets<GameObject>().FirstOrDefault();

			}

			if (gameObject == null)

			{

				Debug.LogWarning("[RaceExplorer] no prefab in " + item.Name);

				continue;

			}

			GameObject gameObject2 = UnityEngine.Object.Instantiate(gameObject, _world.transform, worldPositionStays: false);

			JToken jToken = RaceCourseEnvironment.Profile(variant.Track, variant.Season, variant.Weather, variant.Time);

			if (jToken != null && item.Name == RaceCourseEnvironment.SkyPath(jToken))

			{

				skyDome = gameObject2.transform;

				skyDome.Rotate(Vector3.up, (float)jToken["angle"], Space.Self);

			}

			if (jToken != null && IsWeatherEffect(item.Name, (string?)jToken["effect"]))

			{

				JToken jToken2 = jToken["offset"];

				gameObject2.transform.localPosition = new Vector3((float)jToken2["x"], (float)jToken2["y"], (float)jToken2["z"]);

				rainfall = gameObject2;

				ParticleSystem[] componentsInChildren = gameObject2.GetComponentsInChildren<ParticleSystem>(includeInactive: true);

				int num = 0;

				ParticleSystem[] array = componentsInChildren;

				foreach (ParticleSystem particleSystem in array)

				{

					ParticleSystem.EmissionModule emission = particleSystem.emission;

					emission.enabled = true;

					particleSystem.Play(withChildren: true);

					num += particleSystem.particleCount;

				}

				Debug.LogWarning($"[RaceExplorer] 天气特效实例化 {item.Name} 粒子系统={componentsInChildren.Length} 活跃粒子={num}");

			}

		}

		if (_world.transform.childCount == 0)

		{

			SetStatus("选定的赛场资源包中没有可实例化的 prefab");

			UnityEngine.Object.Destroy(_world);

			_world = null;

			_busy = false;

			yield break;

		}

		foreach (KeyValuePair<string, UmaDatabaseEntry> goal in goals)

		{

			Transform transform = _world.GetComponentsInChildren<Transform>(includeInactive: true).FirstOrDefault((Transform t) => t.name == goal.Key);

			GameObject gameObject3 = UmaAssetManager.Get(goal.Value)?.LoadAsset<GameObject>(Path.GetFileName(goal.Value.Name));

			if ((bool)transform && (bool)gameObject3)

			{

				GameObject gameObject4 = UnityEngine.Object.Instantiate(gameObject3, transform, worldPositionStays: false);

				gameObject4.transform.localPosition = Vector3.zero;

				gameObject4.transform.localRotation = Quaternion.identity;

			}

		}

		int bound = BindCourseTextures(_world, textures);

		yield return UmaViewerBuilder.Instance.LoadUma(character, modelId, mini: false);

		_actor = UmaViewerBuilder.Instance.CurrentUMAContainer;

		if (!_actor || !_actor.Body || !_actor.Head)

		{

			SetStatus($"角色 {character.Id} 模型 {modelId} 加载失败");

			_busy = false;

			ExitExploration();

			yield break;

		}

		Debug.LogWarning($"[RaceExplorer] track={variant.Track} body={_actor.Body.name} head={_actor.Head.name} texturedSlots={bound}");

		_actor.transform.SetParent(_world.transform, worldPositionStays: true);

		_actor.transform.position = FindSpawnPoint(_world.transform);

		_actor.transform.rotation = Quaternion.identity;

		RaceExplorerActorController raceExplorerActorController = _actor.gameObject.AddComponent<RaceExplorerActorController>();

		raceExplorerActorController.InstallGround(_world.transform);

		base.gameObject.AddComponent<CourseBillboardRuntime>().Bind(_world.transform, null);

		EnterRaceScene();

		raceExplorerActorController.Configure(raceCamera, skyDome, character.Id);

		List<CostumeEntry> list2 = UmaViewerMain.Instance.Costumes.Where((CostumeEntry x) => x != null && x.CharaId == character.Id).ToList();

		CostumeEntry costume = ((list2.Count > 0) ? list2[Mathf.Clamp(_costumeDropdown.value, 0, list2.Count - 1)] : null);

		ApplyWeatherDress(_actor, variant, costume);

		JToken jToken3 = RaceCourseEnvironment.Profile(variant.Track, variant.Season, variant.Weather, variant.Time);

		if (jToken3 != null)

		{

			_world.AddComponent<RaceCourseEnvironment>().Apply(jToken3, _actor.transform);

		}

		_panel.SetActive(value: false);

		_launcher.SetActive(value: false);

		SetStatus($"已进入赛场 {variant.Track}。WASD 移动，Shift 加速，右键拖动旋转镜头，滚轮缩放，Esc 退出探索。");

		_busy = false;

	}



	private void ApplyWeatherDress(UmaContainerCharacter actor, RaceVariant variant, CostumeEntry costume)

	{

		bool flag = variant.Weather == 3 || variant.Weather == 4;

		if (!actor)

		{

			return;

		}

		Vector4 vector;

		if (flag)

		{

			vector = ((variant.Weather == 3) ? new Vector4(1f, 0.65f, 0.45f, 0f) : new Vector4(0.8f, 0.5f, 0.3f, 0f));

		}

		else

		{

			vector = Vector4.zero;

		}

		if (flag)

		{

			Shader.SetGlobalColor("_GlobalDirtColor", new Color(0.35f, 0.254f, 0.215f, 1f));

			Shader.SetGlobalColor("_GlobalDirtRimSpecularColor", new Color(0.6f, 0.451f, 0.384f, 1f));

			Shader.SetGlobalColor("_GlobalDirtToonColor", new Color(0.28f, 0.19f, 0.14f, 1f));

		}

		if (costume != null && costume.MasterDressId > 0)

		{

			actor.LiveMasterDressId = costume.MasterDressId;

			actor.LiveHeadModelSubId = costume.BodyTypeSub;

		}

		Debug.LogWarning($"[RaceExplorer] 湿身参数 dress={actor.LiveMasterDressId} sub={costume?.BodyTypeSub}");

		LiveDirtTextureContext liveDirtTextureContext = new LiveDirtTextureContext

		{

			CharacterId = actor.CharaEntry.Id,

			HeadSubId = actor.LiveHeadModelSubId,

			DressId = actor.LiveMasterDressId,

			BodyType = (costume?.BodyType ?? 100),

			BodySub = (costume?.BodyTypeSub ?? 0),

			HasDress = true,

			GeneralDress = false,

			PersonalDress = false

		};

		if (flag)

		{

			actor.ApplyWetTextures(liveDirtTextureContext);

		}

		else

		{

			actor.LiveDirtContext = liveDirtTextureContext;

		}

		Debug.LogWarning(string.Format("[RaceExplorer] 湿身贴图加载 dress={0} ctx={1} arr={2} wet={3}", actor.LiveMasterDressId, (actor.LiveDirtContext == null) ? "null" : actor.LiveDirtContext.HasDress.ToString(), actor.LiveDirtTextureArray?.Length ?? (-1), string.Join("|", (actor.LiveDirtTextureArray ?? new Texture[0]).Select((Texture t) => (!(t == null)) ? t.name : "null").Take(5))));

		LiveDirtTextureContext liveDirtContext = actor.LiveDirtContext;

		int num = actor.LiveDirtTextureArray?.Length ?? 0;

		int num2 = 0;

		bool flag2 = false;

		bool flag3 = false;

		if (liveDirtContext != null && liveDirtContext.HasDress && num > 0)

		{

			Renderer[] componentsInChildren = actor.GetComponentsInChildren<Renderer>(includeInactive: true);

			Material[][] array = new Material[componentsInChildren.Length][];

			for (int num3 = 0; num3 < componentsInChildren.Length; num3++)

			{

				array[num3] = componentsInChildren[num3].sharedMaterials;

			}

			LiveDirtMaterialBindings liveDirtMaterialBindings = LiveDirtMaterialBindings.Register(componentsInChildren, array, liveDirtContext.CharacterId, liveDirtContext.HeadSubId, liveDirtContext.BodySub, liveDirtContext.BodyType, liveDirtContext.BodySub, liveDirtContext.GeneralDress);

			liveDirtMaterialBindings.Install(actor.LiveDirtTextureArray);

			num2 = componentsInChildren.Length;

			flag2 = liveDirtMaterialBindings.BodyEnabled;

			flag3 = liveDirtMaterialBindings.FaceEnabled;

		}

		if (flag)

		{

			Shader.SetGlobalColor("_GlobalDirtColor", new Color(0.35f, 0.254f, 0.215f, 1f));

			Shader.SetGlobalColor("_GlobalDirtRimSpecularColor", new Color(0.6f, 0.451f, 0.384f, 1f));

			Shader.SetGlobalColor("_GlobalDirtToonColor", new Color(0.28f, 0.19f, 0.14f, 1f));

		}

		// The wet and dirt looks are separate shader channels:
		//   _DirtTex / _DirtRate / _DirtScale (mud, on 112 character shaders)
		//   _WetTex  / _WetRate               (rain/snow, on 8 character shaders)
		// Writing the wet images into _DirtTex only drives the mud pass, which is
		// why the outfit kept looking muddy no matter what was loaded.
		int num4 = Shader.PropertyToID("_WetTex");
		int num5 = Shader.PropertyToID("_WetRate");
		float num6 = ((variant.Weather == 3) ? 1f : 0.7f);
		int num7 = 0;
		Shader.SetGlobalFloat(num5, flag ? num6 : 0f);
		Renderer[] componentsInChildren3 = actor.GetComponentsInChildren<Renderer>(includeInactive: true);
		foreach (Renderer renderer2 in componentsInChildren3)
		{
			if (!renderer2)
			{
				continue;
			}
			Material[] materials2 = renderer2.materials;
			foreach (Material material2 in materials2)
			{
				if (!material2)
				{
					continue;
				}
				if (material2.HasProperty(num5))
				{
					material2.SetFloat(num5, flag ? num6 : 0f);
				}
				if (!flag || num == 0 || !material2.HasProperty(num4))
				{
					continue;
				}
				Texture texture = actor.LiveDirtTextureArray[0];
				if ((bool)texture)
				{
					material2.SetTexture(num4, texture);
					num7++;
				}
			}
		}
		Debug.LogWarning($"[RaceExplorer] 湿身效果 weather={variant.Weather} _WetTex写入={num7} 强度={num6} 贴图={num} 绑定={num2}");
	}


	private static bool IsWeatherEffect(string entryName, string effectName)

	{

		if (string.IsNullOrEmpty(effectName))

		{

			return false;

		}

		string[] array = RaceCourseEnvironment.EffectPaths(effectName);

		foreach (string b in array)

		{

			if (string.Equals(entryName, b, StringComparison.OrdinalIgnoreCase))

			{

				return true;

			}

		}

		return false;

	}



	private static int BindCourseTextures(GameObject world, Dictionary<string, UmaDatabaseEntry> entries)

	{

		Dictionary<Material, Dictionary<string, Texture>> dictionary = new Dictionary<Material, Dictionary<string, Texture>>();

		Dictionary<string, Texture> dictionary2 = new Dictionary<string, Texture>();

		foreach (KeyValuePair<string, UmaDatabaseEntry> entry in entries)

		{

			AssetBundle assetBundle = UmaAssetManager.Get(entry.Value);

			if ((bool)assetBundle)

			{

				dictionary2[entry.Key] = assetBundle.LoadAsset<Texture>(Path.GetFileName(entry.Value.Name));

			}

		}

		AssetHolder[] componentsInChildren = world.GetComponentsInChildren<AssetHolder>(includeInactive: true);

		foreach (AssetHolder assetHolder in componentsInChildren)

		{

			if (assetHolder._assetTable?.list == null)

			{

				continue;

			}

			foreach (StringObjectPair item in assetHolder._assetTable.list)

			{

				if (item == null || !(item.Value is Material key) || string.IsNullOrEmpty(item.Key))

				{

					continue;

				}

				bool flag = item.Key.StartsWith("sub_material_", StringComparison.Ordinal);

				if (!flag && !item.Key.StartsWith("material_", StringComparison.Ordinal))

				{

					continue;

				}

				string key2 = item.Key.Substring(flag ? 13 : 9).Split('_')[0] + (flag ? "_sub" : "");

				if (dictionary2.TryGetValue(key2, out var value) && (bool)value)

				{

					if (!dictionary.TryGetValue(key, out var value2))

					{

						value2 = (dictionary[key] = new Dictionary<string, Texture>());

					}

					value2[flag ? "_SubTex" : "_MainTex"] = value;

				}

			}

		}

		int num = 0;

		MaterialPropertyBlock materialPropertyBlock = new MaterialPropertyBlock();

		Renderer[] componentsInChildren2 = world.GetComponentsInChildren<Renderer>(includeInactive: true);

		foreach (Renderer renderer in componentsInChildren2)

		{

			Material[] sharedMaterials = renderer.sharedMaterials;

			for (int j = 0; j < sharedMaterials.Length; j++)

			{

				if (!sharedMaterials[j] || !dictionary.TryGetValue(sharedMaterials[j], out var value3))

				{

					continue;

				}

				renderer.GetPropertyBlock(materialPropertyBlock, j);

				foreach (KeyValuePair<string, Texture> item2 in value3)

				{

					materialPropertyBlock.SetTexture(item2.Key, item2.Value);

				}

				renderer.SetPropertyBlock(materialPropertyBlock, j);

				num++;

			}

		}

		return num;

	}



	private void EnterRaceScene()

	{

		viewerScene = SceneManager.GetActiveScene();

		Camera main = Camera.main;

		GameObject[] rootGameObjects = viewerScene.GetRootGameObjects();

		Light light = UnityEngine.Object.FindObjectsOfType<Light>().FirstOrDefault((Light l) => l.enabled && l.type == LightType.Directional);

		raceScene = SceneManager.CreateScene("RaceStadiumExploration");

		SceneManager.SetActiveScene(raceScene);

		SceneManager.MoveGameObjectToScene(_world, raceScene);

		raceCamera = new GameObject("Race Camera", typeof(Camera), typeof(AudioListener)).GetComponent<Camera>();

		if ((bool)main)

		{

			raceCamera.CopyFrom(main);

		}

		raceCamera.targetTexture = null;

		raceCamera.tag = "MainCamera";

		raceCamera.rect = new Rect(0f, 0f, 1f, 1f);

		raceCamera.enabled = true;

		raceCamera.farClipPlane = Mathf.Max(4000f, raceCamera.farClipPlane);

		if ((bool)skyDome)

		{

			Renderer[] componentsInChildren = skyDome.GetComponentsInChildren<Renderer>();

			foreach (Renderer renderer in componentsInChildren)

			{

				raceCamera.farClipPlane = Mathf.Max(raceCamera.farClipPlane, renderer.bounds.extents.magnitude * 2f + 100f);

			}

		}

		if ((bool)light)

		{

			Light light2 = new GameObject("Course Sun").AddComponent<Light>();

			light2.type = LightType.Directional;

			light2.color = light.color;

			light2.intensity = light.intensity;

			light2.shadows = light.shadows;

			light2.transform.rotation = light.transform.rotation;

			RenderSettings.sun = light2;

		}

		GameObject[] array = rootGameObjects;

		foreach (GameObject gameObject in array)

		{

			if ((bool)gameObject && gameObject != _world && gameObject.activeSelf)

			{

				pausedRoots.Add(gameObject);

				gameObject.SetActive(value: false);

			}

		}

	}



	private void ExitExploration()

	{

		if (_busy)

		{

			return;

		}

		_busy = true;

		if (raceScene.IsValid() && raceScene.isLoaded)

		{

			SceneManager.SetActiveScene(viewerScene);

			if ((bool)raceCamera)

			{

				raceCamera.gameObject.SetActive(value: false);

			}

			foreach (GameObject pausedRoot in pausedRoots)

			{

				if ((bool)pausedRoot)

				{

					pausedRoot.SetActive(value: true);

				}

			}

			pausedRoots.Clear();

			SceneManager.UnloadSceneAsync(raceScene);

			raceScene = default;

		}

		skyDome = null;

		rainfall = null;

		if (_world != null)

		{

			UnityEngine.Object.Destroy(_world);

		}

		_world = null;

		if (UmaViewerBuilder.Instance.CurrentUMAContainer != null)

		{

			UmaViewerBuilder.Instance.UnloadUma();

		}

		_actor = null;

		if (UmaViewerBuilder.Instance.CurrentOtherContainer != null)

		{

			UmaViewerBuilder.Instance.UnloadProp();

		}

		UmaAssetManager.UnloadAllBundle();

		if (_previousCharacter != null && !string.IsNullOrEmpty(_previousCostumeId))

		{

			StartCoroutine(RestorePreviousActor());

		}

		else

		{

			FinishExit();

		}

	}



	private IEnumerator RestorePreviousActor()

	{

		yield return UmaViewerBuilder.Instance.LoadUma(_previousCharacter, _previousCostumeId, mini: false);

		FinishExit();

	}



	private void FinishExit()

	{

		Camera main = Camera.main;

		if (main != null)

		{

			main.transform.position = _previousCameraPosition;

			main.transform.rotation = _previousCameraRotation;

		}

		_previousActor = null;

		_previousCharacter = null;

		_previousCostumeId = null;

		_launcher.SetActive(value: true);

		_panel.SetActive(value: false);

		_busy = false;

	}



	private void Update()

	{

		if (!(_world == null) && Input.GetKeyDown(KeyCode.Escape))

		{

			ExitExploration();

		}

	}



	private static Vector3 FindSpawnPoint(Transform root)

	{

		Transform[] componentsInChildren = root.GetComponentsInChildren<Transform>(includeInactive: true);

		foreach (Transform transform in componentsInChildren)

		{

			if (transform.name.IndexOf("start", StringComparison.OrdinalIgnoreCase) >= 0 || transform.name.IndexOf("pos_gate", StringComparison.OrdinalIgnoreCase) >= 0)

			{

				return transform.position;

			}

		}

		return root.position + Vector3.up * 0.05f;

	}



	private void SetStatus(string text)

	{

		if (_status != null)

		{

			_status.text = text;

		}

		Debug.LogWarning("[RaceExplorer] " + text);

	}



	private static string SeasonName(int v)

	{

		return (new string[6] { "默认", "春", "夏", "秋", "冬", "樱" })[Mathf.Clamp(v, 0, 5)];

	}



	private static string WeatherName(int v)

	{

		return (new string[5] { "默认", "晴", "阴", "雨", "雪" })[Mathf.Clamp(v, 0, 4)];

	}



	private static string TimeName(int v)

	{

		return (new string[5] { "默认", "早晨", "白天", "傍晚", "夜晚" })[Mathf.Clamp(v, 0, 4)];

	}

}

