// ===== YouTube fix for Webkit fullscreen =========
(function () {
    if (!/(^|\.)youtube\.com$/.test(location.hostname))
        return;

    var players = ['#player-container-id', 'ytm-player', '#movie_player', '.html5-video-player'];

    ['requestFullscreen', 'webkitRequestFullscreen', 'webkitRequestFullScreen'].forEach(function (name) {
        var original = Element.prototype[name];
        if (!original)
            return;
        HTMLVideoElement.prototype[name] = function () {
            var player = null;
            for (var i = 0; i < players.length && !player; i++)
                player = this.closest(players[i]);
            var target = player && player !== this ? player : this;
            if (document.fullscreenElement === target)
                return document.exitFullscreen();
            return original.apply(target, arguments);
        };
    });
    ['webkitExitFullscreen', 'webkitExitFullScreen'].forEach(function (name) {
        HTMLVideoElement.prototype[name] = function () {
            if (document.fullscreenElement)
                document.exitFullscreen();
        };
    });
})();
