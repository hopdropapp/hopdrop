# Layout of the Hopdrop disk image, for dmgbuild (scripts/make-dmg.sh):
# Hopdrop beside a link to Applications, on background.tiff.
# Positions are points in the window, the centers of the icons; they match
# the ends of the flight path in background.html.
import os.path

app = defines['app']  # noqa: F821 (given by dmgbuild)
here = os.path.dirname(os.path.abspath(defines['settings']))  # noqa: F821

files = [app]
symlinks = {'Applications': '/Applications'}
icon = os.path.join(app, 'Contents', 'Resources', 'AppIcon.icns')

format = 'ULFO'
filesystem = 'HFS+'

background = os.path.join(here, 'background.tiff')
# 400 points of background under a 28-point title bar.
window_rect = ((240, 160), (640, 428))
default_view = 'icon-view'
show_status_bar = False
show_tab_view = False
show_toolbar = False
show_pathbar = False
show_sidebar = False

icon_size = 80
text_size = 13
icon_locations = {
    os.path.basename(app): (180, 200),
    'Applications': (460, 200),
}
