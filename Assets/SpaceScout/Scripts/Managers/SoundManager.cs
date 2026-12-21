// Copyright (c) 2025-2026 Neuroblast Inc. (Delaware C Corporation)
// All rights reserved.
//
// This source code is the proprietary and confidential property of
// Neuroblast Inc. Unauthorized copying, distribution, or modification
// is strictly prohibited. See AUTHORS.md for contributor information.


using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Ami.BroAudio;
using System.IO;

// HandHunt port: early execution order (PlayerPID plays sounds in its Awake) and cleared when the scene unloads.
[DefaultExecutionOrder(-90)]
public class SoundManager : MonoBehaviour {
  public static SoundManager Instance;

  [SerializeField] SoundID collectSound;
  [SerializeField] SoundID gameOverSound;
  [SerializeField] SoundID hurtSound;
  [SerializeField] SoundID movingSound;
  [SerializeField] SoundID planetPopSound1;
  [SerializeField] SoundID planetPopSound2;
  [SerializeField] SoundID planetPopSound3;
  [SerializeField] SoundID shieldOnSound;
  [SerializeField] SoundID shieldLingerSound;
  [SerializeField] SoundID shieldOffSound;
  [SerializeField] SoundID alertSound;
  [SerializeField] SoundID cometSound;
  [SerializeField] SoundID ambienceSound;
  [SerializeField] int numberOfActivePlayers;
  List<IAudioPlayer> playerList;
  [SerializeField] bool showList;

  void Awake() {
    Instance = this;
    playerList = new();
  }

  void OnDestroy() {
    if (Instance == this) Instance = null;
  }
  void playSound(SoundID id) {
    IAudioPlayer player = BroAudio.Play(id);
    // playerList.Add(player);
    // player.OnEnd(_ => playerList.Remove(player));
  }

  void Update() {
    // if (showList) {
    //   Debug.Log(playerList.Count);
    //   string playersString = "Start Of Frame\n\n";
    //   foreach (IAudioPlayer player in playerList)
    //     playersString += player.ID.ToString() + "\n";
    //   playersString += "\n\nEnd Of Frame\n\n";
    //   File.AppendAllText("players.txt", playersString);
    // }
    // Debug.Log(playerList.Count);
    numberOfActivePlayers = playerList.Count;
  }

  public void PlayCollectSound() {
    playSound(collectSound);
  }
  public void PlayGameOverSound() {
    playSound(gameOverSound);
  }
  public void PlayHurtSound() {
    playSound(hurtSound);
  }
  public void PlayMovingSound() {
    playSound(movingSound);
  }
  public void PlayPlanetPop1Sound() {
    playSound(planetPopSound1);
  }
  public void PlayPlanetPop2Sound() {
    playSound(planetPopSound2);
  }
  public void PlayPlanetPop3Sound() {
    playSound(planetPopSound3);
  }
  public void PlayShieldLingerSound() {
    playSound(shieldLingerSound);
  }
  public void PlayShieldOnSound() {
    playSound(shieldOnSound);
  }
  public void PlayShieldOffSound() {
    playSound(shieldOffSound);
  }
  public void PlayAlertSound() {
    playSound(alertSound);
  }
  public void PlayCometSound() {
    playSound(cometSound);
  }
  public void PlayAmbienceSound() {
    playSound(ambienceSound);
  }


  public void StopMovingSound() {
    BroAudio.Stop(movingSound);
  }
  public void StopShieldLingerSound() {
    BroAudio.Stop(shieldLingerSound);
  }
  public void StopAlertSound() {
    BroAudio.Stop(alertSound);
  }


  public void StopAmbienceSound() {
    BroAudio.Stop(BroAudioType.Ambience);
  }
  public void PauseSoundGame() {
    BroAudio.Pause(BroAudioType.SFX);
    BroAudio.Pause(BroAudioType.Ambience);
  }
  public void ResumeSoundGame() {
    BroAudio.UnPause(BroAudioType.SFX);
    BroAudio.UnPause(BroAudioType.Ambience);
  }
  public void StopSoundGame() {
    // BroAudio.UnPause(BroAudioType.SFX);
    // BroAudio.UnPause(BroAudioType.Ambience);
    BroAudio.Stop(BroAudioType.All);
  }


  public void SetMasterVolume(float volume) {
    if (volume < 0) volume = 0;
    if (volume > 10) volume = 10;
    BroAudio.SetVolume(volume);
  }
  public void SetSFXVolume(float volume) {
    if (volume < 0) volume = 0;
    if (volume > 10) volume = 10;
    BroAudio.SetVolume(BroAudioType.SFX, volume);
  }
  public void SetAmbienceVolume(float volume) {
    if (volume < 0) volume = 0;
    if (volume > 10) volume = 10;
    BroAudio.SetVolume(BroAudioType.Ambience, volume);
  }
  public void SetMusicVolume(float volume) {
    if (volume < 0) volume = 0;
    if (volume > 10) volume = 10;
    BroAudio.SetVolume(BroAudioType.Music, volume);
  }


  public float GetShieldOffLenght() {
    return shieldOffSound.GetAudioClip().length;
  }
}
