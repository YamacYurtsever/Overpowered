// Browser-only helpers for the web build (see BrowserSupport.cs).
mergeInto(LibraryManager.library, {
  // Every agent's Secondary is the right mouse button: the browser's own menu must not open over the game.
  OverpoweredBlockContextMenu: function () {
    var block = function (e) { e.preventDefault(); };
    document.addEventListener('contextmenu', block);
    if (Module && Module.canvas) Module.canvas.addEventListener('contextmenu', block);
  },
  // True while the tab is hidden (browsers slow hidden tabs down to about one update a second).
  OverpoweredTabHidden: function () {
    return document.hidden ? 1 : 0;
  },
  // The request to send to the lobby service when the tab closes (an empty url: nothing to send). A closing page
  // cannot wait for the game, so a keepalive request goes out on its own after the page is gone.
  OverpoweredSetLeave: function (url, token) {
    window.overpoweredLeave = { url: UTF8ToString(url), token: UTF8ToString(token) };
    if (window.overpoweredLeaveHooked) return;
    window.overpoweredLeaveHooked = true;
    window.addEventListener('pagehide', function () {
      var leave = window.overpoweredLeave;
      if (!leave || !leave.url) return;
      window.overpoweredLeave = null;
      try {
        fetch(leave.url, { method: 'DELETE', keepalive: true, headers: { 'Authorization': 'Bearer ' + leave.token } });
      } catch (e) { }
    });
  },
});
