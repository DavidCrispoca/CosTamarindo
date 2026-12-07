using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using CosTamarindo.Auth;
using CosTamarindo.Core;

namespace CosTamarindo.UI
{
    /// <summary>
    /// Controla la pantalla de acceso: usuario + PIN, con estados de validación,
    /// error, «conectando» y bloqueo progresivo.
    ///
    /// Habla con <see cref="AuthStub"/>, que hoy es local. El día que exista el
    /// backend de F5 solo cambia el stub; este controlador no se toca.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LoginController : MonoBehaviour
    {
        [Header("Referencias")]
        [SerializeField] private TMP_Text statusText;
        [SerializeField] private Button enterButton;

        [Header("Escenas")]
        [SerializeField] private string gameSceneName = "Game";

        private bool busy;

        private static Color ErrorColor => Theme.Error;
        private static Color InfoColor => Theme.InkSoft;
        private static Color OkColor => Theme.Palm;

        private void Awake()
        {
            if (enterButton != null) enterButton.onClick.AddListener(Submit);

            // Flujo actualizado: se juega de forma anónima. Si el puntaje entra al
            // top 5, el nombre + PIN se piden al final para reclamarlo.
            SetStatus("Juegas de forma anónima. Si entras al top 5, puedes reclamar tu nombre con un PIN.", InfoColor);
        }

        private void Update()
        {
            if (enterButton != null && !busy)
                enterButton.interactable = true;
        }

        public void Submit()
        {
            if (busy) return;
            StartCoroutine(GoToGame());
        }

        private IEnumerator GoToGame()
        {
            busy = true;
            if (enterButton != null) enterButton.interactable = false;
            SetStatus("Cargando partida…", InfoColor);
            yield return null;

            if (!string.IsNullOrEmpty(gameSceneName) && Application.CanStreamedLevelBeLoaded(gameSceneName))
                SceneManager.LoadScene(gameSceneName, LoadSceneMode.Single);
            else
            {
                SetStatus("No se encontró la escena '" + gameSceneName + "' en Build Settings.", ErrorColor);
                busy = false;
                if (enterButton != null) enterButton.interactable = true;
            }
        }

        private void SetStatus(string message, Color color)
        {
            if (statusText == null) return;
            statusText.text = message;
            statusText.color = color;
        }
    }
}
