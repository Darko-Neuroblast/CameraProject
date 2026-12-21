using System;
using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

namespace HandHunt
{
  /// <summary>
  ///   Runs Neuroblast's Space Scout (its own scene, <see cref="SceneName"/>) inside HandHunt.
  ///   The game is unchanged apart from its input: the calibrated palm height replaces the Neuroblast controller
  ///   (see SpaceCoupler). The scene is loaded additively and unloaded as a whole, so nothing of it stays behind.
  /// </summary>
  public sealed class SpaceScoutHost : MonoBehaviour
  {
    public const string SceneName = "SpaceScout";

    /// <summary>The game's "Main menu" button: HandHunt returns to its own menu.</summary>
    public static event Action ExitRequested;

    private static SpaceScoutHost s_instance;

    public bool Running { get; private set; }
    public bool Busy { get; private set; }

    private Camera _hostCamera;
    private Scene _scene;
    private SimulationMode2D _hostSimulation;

    public void Init(Camera hostCamera)
    {
      _hostCamera = hostCamera;
      s_instance = this;
    }

    private void OnDestroy()
    {
      if (s_instance == this) s_instance = null;
    }

    public void Enter()
    {
      if (Running || Busy) return;
      StartCoroutine(Load());
    }

    public void Leave()
    {
      if (!Running || Busy) return;
      StartCoroutine(Unload(false));
    }

    /// <summary>Called by the game's Restart (and its auto-continue after game over).</summary>
    public static void Restart()
    {
      if (s_instance != null && s_instance.Running && !s_instance.Busy) s_instance.StartCoroutine(s_instance.Unload(true));
    }

    public static void ExitToMenu() => ExitRequested?.Invoke();

    /// <summary>Holds the game while HandHunt shows something over it (reach calibration).</summary>
    public void SetPaused(bool paused)
    {
      if (Running && PauseController.Instance != null) PauseController.Instance.ForcedPause(paused);
    }

    private IEnumerator Load()
    {
      Busy = true;
      // Space Scout sizes and places everything from Camera.main: only its own camera may be active.
      if (_hostCamera != null) _hostCamera.gameObject.SetActive(false);
      // Its pickups and hits are 2D triggers. HandHunt keeps 2D physics off (it doesn't use it); on while the game runs.
      _hostSimulation = Physics2D.simulationMode;
      Physics2D.simulationMode = SimulationMode2D.FixedUpdate;

      yield return SceneManager.LoadSceneAsync(SceneName, LoadSceneMode.Additive);
      _scene = SceneManager.GetSceneByName(SceneName);
      // Objects it creates at runtime then belong to its scene, so unloading removes them too.
      SceneManager.SetActiveScene(_scene);
      RemoveSecondEventSystem();
      Running = true;
      Busy = false;
    }

    private IEnumerator Unload(bool reload)
    {
      Busy = true;
      if (SoundManager.Instance != null) SoundManager.Instance.StopSoundGame(); // BroAudio's players live outside the scene
      if (_scene.IsValid() && _scene.isLoaded) yield return SceneManager.UnloadSceneAsync(_scene);
      Running = false;
      if (reload)
      {
        yield return Load();
        yield break;
      }
      Physics2D.simulationMode = _hostSimulation;
      if (_hostCamera != null) _hostCamera.gameObject.SetActive(true);
      Busy = false;
    }

    /// <summary>The game scene brings its own EventSystem; HandHunt's already handles every canvas.</summary>
    private void RemoveSecondEventSystem()
    {
      foreach (var root in _scene.GetRootGameObjects())
      foreach (var system in root.GetComponentsInChildren<EventSystem>(true))
      {
        if (EventSystem.current != null && EventSystem.current != system) Destroy(system.gameObject);
      }
    }
  }
}
