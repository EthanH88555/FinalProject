mergeInto(LibraryManager.library, {
  // Browsers refuse pointer lock for about a second after it ends, or without a user gesture. Unity ignores the promise
  // requestPointerLock() returns, so the refusal became an unhandled rejection and the loader's fatal error dialog.
  // Mark every refusal as handled; the request simply fails and the next click asks again (see CursorLock.cs).
  InstallPointerLockGuard: function () {
    if (typeof Element === 'undefined' || !Element.prototype.requestPointerLock) return;
    var original = Element.prototype.requestPointerLock;
    if (original.unityGuarded) return;
    var guarded = function () {
      var result;
      try { result = original.apply(this, arguments); } catch (e) { return undefined; }
      if (result && typeof result.catch === 'function') result.catch(function () {});
      return result;
    };
    guarded.unityGuarded = true;
    Element.prototype.requestPointerLock = guarded;
  }
});
