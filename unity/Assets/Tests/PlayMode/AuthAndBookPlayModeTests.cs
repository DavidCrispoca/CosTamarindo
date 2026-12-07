using System.Collections;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using CosTamarindo.Auth;
using CosTamarindo.Core;
using CosTamarindo.Gameplay;
using CosTamarindo.Net;
using CosTamarindo.UI;

namespace CosTamarindo.Tests
{
    /// <summary>
    /// Pruebas de la autenticación local y del Libro.
    ///
    /// Las reglas de <see cref="AuthStub"/> no son un detalle del stub: son el
    /// diseño de A.8.5 (validación de entrada y bloqueo progresivo). Cuando F5
    /// cambie la implementación por Supabase, estos tests deben seguir pasando.
    /// </summary>
    public class AuthAndBookPlayModeTests
    {
        private const string SceneName = "Game";

        [SetUp]
        public void SetUp() => AuthStub.ResetForTests();

        [TearDown]
        public void TearDown() => AuthStub.ResetForTests();

        // ── A.8.5: validación de entrada ─────────────────────────────────

        [UnityTest]
        public IEnumerator RejectsUsernameTooShort()
        {
            AuthResult result = default;
            yield return AuthStub.SignIn("ab", "1234", r => result = r);

            Assert.AreEqual(AuthStatus.InvalidInput, result.Status);
            Assert.IsFalse(result.Ok, "Un usuario de 2 caracteres no debe autenticarse.");
        }

        [UnityTest]
        public IEnumerator RejectsUsernameWithInvalidCharacters()
        {
            AuthResult result = default;
            yield return AuthStub.SignIn("ana perez!", "1234", r => result = r);

            Assert.AreEqual(AuthStatus.InvalidInput, result.Status,
                "Espacios y símbolos deben rechazarse: el usuario viaja en un correo sintético.");
        }

        [UnityTest]
        public IEnumerator RejectsPinThatIsNotFourDigits()
        {
            AuthResult result = default;
            yield return AuthStub.SignIn("ana", "123", r => result = r);

            Assert.AreEqual(AuthStatus.InvalidInput, result.Status);

            result = default;
            yield return AuthStub.SignIn("ana", "12a4", r => result = r);

            Assert.AreEqual(AuthStatus.InvalidInput, result.Status, "El PIN debe ser numérico.");
        }

        // ── Flujo correcto ───────────────────────────────────────────────

        [UnityTest]
        public IEnumerator FirstLoginCreatesAccountAndReturnsTokenInMemory()
        {
            AuthResult result = default;
            yield return AuthStub.SignIn("ana_01", "1234", r => result = r);

            Assert.AreEqual(AuthStatus.Success, result.Status);
            Assert.IsTrue(AuthStub.IsAuthenticated);
            Assert.AreEqual("ana_01", AuthStub.CurrentUser);
            Assert.IsFalse(string.IsNullOrEmpty(AuthStub.SessionToken), "El token debe vivir en memoria.");

            // No debe tocarse PlayerPrefs: el token y el usuario son volátiles (A.8.9).
            Assert.IsFalse(PlayerPrefs.HasKey("ct.token"));
            Assert.IsFalse(PlayerPrefs.HasKey("ct.user"));
        }

        [UnityTest]
        public IEnumerator WrongPinForExistingAccountFails()
        {
            AuthResult first = default;
            yield return AuthStub.SignIn("beto", "1111", r => first = r);
            Assert.AreEqual(AuthStatus.Success, first.Status);

            AuthResult second = default;
            yield return AuthStub.SignIn("beto", "2222", r => second = r);

            Assert.AreEqual(AuthStatus.WrongCredentials, second.Status);
            Assert.IsFalse(second.Ok);
        }

        // ── A.8.5: bloqueo progresivo ────────────────────────────────────

        [UnityTest]
        public IEnumerator FiveFailures_LockTheAccount()
        {
            // Crea la cuenta con PIN 1111.
            AuthResult created = default;
            yield return AuthStub.SignIn("carla", "1111", r => created = r);
            Assert.AreEqual(AuthStatus.Success, created.Status);

            // Cinco intentos fallidos consecutivos.
            for (int attempt = 1; attempt <= AuthStub.MaxAttempts; attempt++)
            {
                AuthResult failed = default;
                yield return AuthStub.SignIn("carla", "9999", r => failed = r);

                Assert.IsFalse(failed.Ok, $"El intento {attempt} no debe pasar.");
            }

            Assert.IsTrue(AuthStub.IsLocked, "Tras 5 fallos la cuenta debe quedar bloqueada.");
            Assert.Greater(AuthStub.SecondsUntilUnlock, 0f, "Debe haber una cuenta atrás activa.");

            // Con la cuenta bloqueada ni siquiera el PIN correcto entra.
            AuthResult duringLock = default;
            yield return AuthStub.SignIn("carla", "1111", r => duringLock = r);
            Assert.AreEqual(AuthStatus.Locked, duringLock.Status,
                "El bloqueo debe aplicarse antes de validar el PIN.");
        }

        [UnityTest]
        public IEnumerator SuccessfulLoginResetsFailureCounter()
        {
            AuthResult created = default;
            yield return AuthStub.SignIn("dani", "1234", r => created = r);
            Assert.AreEqual(AuthStatus.Success, created.Status);

            AuthResult fail = default;
            yield return AuthStub.SignIn("dani", "0000", r => fail = r);
            Assert.AreEqual(AuthStatus.WrongCredentials, fail.Status);
            Assert.AreEqual(1, AuthStub.FailedAttempts);

            AuthResult ok = default;
            yield return AuthStub.SignIn("dani", "1234", r => ok = r);
            Assert.AreEqual(AuthStatus.Success, ok.Status);
            Assert.AreEqual(0, AuthStub.FailedAttempts, "Un acierto debe limpiar el contador.");
        }

        // ── Libro de la colección (F2) ───────────────────────────────────

        [UnityTest]
        public IEnumerator Book_OpensAndCloses()
        {
            yield return SceneManager.LoadSceneAsync(SceneName);
            yield return null;
            yield return null;

            var book = Object.FindFirstObjectByType<BookView>();
            Assert.IsNotNull(book, "La escena Game debe tener un BookView.");

            Assert.IsFalse(book.IsOpen, "El Libro debe arrancar cerrado.");
            book.Open();
            Assert.IsTrue(book.IsOpen);
            book.Close();
            Assert.IsFalse(book.IsOpen);
        }

        [UnityTest]
        public IEnumerator CatchingCollectible_UnlocksItInTheBook()
        {
            yield return SceneManager.LoadSceneAsync(SceneName);
            yield return null;
            yield return null;

            var gm = GameManager.Instance;
            Assert.IsNotNull(gm);

            ItemCatalog.TryGet("item_tamarindo", out var tamarindo);
            CollectionBook.ResetAll(new[] { tamarindo.Id });
            Assert.IsFalse(CollectionBook.IsUnlocked(tamarindo.Id), "Debe empezar bloqueado.");

            gm.StartMatch();
            gm.RegisterCatch(tamarindo);

            Assert.IsTrue(CollectionBook.IsUnlocked(tamarindo.Id),
                "Capturar un coleccionable debe desbloquearlo en el Libro.");

            // La basura no es coleccionable: capturarla no debe desbloquear nada.
            ItemCatalog.TryGet("item_basura", out var basura);
            CollectionBook.ResetAll(new[] { basura.Id });
            gm.RegisterCatch(basura);
            Assert.IsFalse(CollectionBook.IsUnlocked(basura.Id), "La basura no entra al Libro.");
        }

        [UnityTest]
        public IEnumerator LoginScene_InstructionsAreReadableAndEscapedCorrectly()
        {
            yield return SceneManager.LoadSceneAsync("Login");
            yield return null;

            var go = GameObject.Find("StatusText (1)");
            Assert.IsNotNull(go, "La escena Login debe tener el texto de instrucciones.");

            var tmp = go.GetComponent<TMP_Text>();
            Assert.IsNotNull(tmp);
            Assert.IsFalse(tmp.text.Contains("\\xE9") || tmp.text.Contains("/xE9"),
                "El texto no debe mostrar secuencias escapadas literalmente.");
            Assert.IsTrue(tmp.text.Contains("Muévete"),
                "Las instrucciones deben explicar claramente cómo mover a la Palenquera.");
            Assert.AreEqual(0f, tmp.margin.z, 0.01f, "El margen derecho no debe desbordar la tarjeta.");
        }

        [UnityTest]
        public IEnumerator Leaderboard_OpensCleanlyWithoutPauseOverlay_AndBuildsNonZeroRows()
        {
            yield return SceneManager.LoadSceneAsync(SceneName);
            yield return null;
            yield return null;

            var lb = Object.FindFirstObjectByType<LeaderboardView>();
            Assert.IsNotNull(lb, "La escena Game debe tener LeaderboardView.");

            lb.Open();
            yield return null;
            Assert.IsTrue(lb.IsOpen);
            Assert.IsTrue(LeaderboardView.AnyOpen);

            var pausePanel = GameObject.Find("PausePanel");
            Assert.IsNull(pausePanel, "PausePanel no debe quedar activo encima/detrás del Top 5.");

            var buildRows = typeof(LeaderboardView).GetMethod(
                "BuildRows",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(buildRows);

            var sample = new[]
            {
                new LeaderboardEntry { rank_position = 1, username = "SantyCrispoca", best_score = 2124, is_me = false },
                new LeaderboardEntry { rank_position = 2, username = "Aleja", best_score = 2013, is_me = true },
            };
            buildRows.Invoke(lb, new object[] { sample });
            Canvas.ForceUpdateCanvases();

            var row = GameObject.Find("Row_1");
            Assert.IsNotNull(row);
            foreach (var childName in new[] { "Rank", "Name", "Score" })
            {
                var rt = row.transform.Find(childName)?.GetComponent<RectTransform>();
                Assert.IsNotNull(rt, $"La fila debe contener {childName}.");
                Assert.Greater(rt.rect.height, 30f, $"{childName} debe tener alto visible (> 30px).");
            }

            lb.Close();
            yield return null;
            Assert.IsFalse(lb.IsOpen);
        }

        [UnityTest]
        public IEnumerator PauseAudioSettings_InstallsInsidePauseCardBounds()
        {
            yield return SceneManager.LoadSceneAsync(SceneName);
            yield return null;
            yield return null;

            var gm = GameManager.Instance;
            gm.Pause();
            yield return null;
            Canvas.ForceUpdateCanvases();

            var pausePanel = GameObject.Find("PausePanel");
            Assert.IsNotNull(pausePanel, "PausePanel debe estar activo al pausar.");

            var card = pausePanel.transform.Find("Card")?.GetComponent<RectTransform>();
            var audio = card != null ? card.Find("PauseAudioSettings")?.GetComponent<RectTransform>() : null;
            Assert.IsNotNull(card);
            Assert.IsNotNull(audio, "PauseAudioSettings debe instalarse dentro de PausePanel/Card.");

            float cardBottom = -card.rect.height * 0.5f;
            float audioBottom = audio.anchoredPosition.y - audio.rect.height * 0.5f;
            Assert.Greater(audioBottom, cardBottom + 16f,
                "Los controles de audio deben quedar dentro de la tarjeta de pausa.");

            gm.Resume();
        }
    }
}
