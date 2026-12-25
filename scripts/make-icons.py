"""Takes the icons the app uses out of Microsoft's Fluent System Icons font (MIT), which the WPF-UI package brings,
and writes them as outlines, so that they are the same on every system.

    python scripts/make-icons.py <Wpf.Ui.dll> src/OddPdfs/UI/Icons.cs
"""
import io, re, sys
from fontTools.ttLib import TTFont
from fontTools.pens.svgPathPen import SVGPathPen
from fontTools.pens.transformPen import TransformPen

ICONS = {
    'Open': 'folder_open', 'Save': 'save', 'Print': 'print', 'Undo': 'arrow_undo', 'Redo': 'arrow_redo', 'Search': 'search',
    'ZoomIn': 'zoom_in', 'ZoomOut': 'zoom_out', 'FitWidth': 'auto_fit_width', 'FitPage': 'page_fit', 'Panel': 'panel_left', 'More': 'more_horizontal',
    'Close': 'dismiss', 'Add': 'add', 'Select': 'cursor', 'Highlight': 'highlight', 'Underline': 'text_underline', 'Strike': 'text_strikethrough',
    'Pen': 'inking_tool', 'Text': 'text_t', 'Sign': 'signature', 'Note': 'comment', 'BlackOut': 'eye_off', 'Shapes': 'shapes',
    'Rectangle': 'rectangle_landscape', 'Oval': 'circle', 'Line': 'line', 'Arrow': 'arrow_up_right', 'Picture': 'image', 'PictureAdd': 'image_add',
    'RotateRight': 'arrow_rotate_clockwise', 'RotateLeft': 'arrow_rotate_counterclockwise', 'Delete': 'delete', 'Copy': 'copy', 'Document': 'document',
    'DocumentAdd': 'document_add', 'Documents': 'document_multiple', 'Split': 'split_vertical', 'Merge': 'merge', 'Export': 'arrow_export', 'Lock': 'lock_closed',
    'Unlock': 'lock_open', 'Scan': 'scan_text', 'Smaller': 'arrow_minimize', 'Settings': 'settings', 'Info': 'info', 'Moon': 'weather_moon',
    'FullScreen': 'full_screen_maximize', 'Down': 'chevron_down', 'Up': 'chevron_up', 'Left': 'chevron_left', 'Right': 'chevron_right', 'Done': 'checkmark',
    'Warning': 'warning', 'Outline': 'text_bullet_list_tree', 'Pages': 'grid', 'Hand': 'hand_draw', 'Form': 'form', 'Folder': 'folder', 'Heart': 'heart',
    'New': 'sparkle', 'Bug': 'bug', 'Chat': 'chat', 'Layer': 'layer', 'Refresh': 'arrow_sync', 'Eraser': 'eraser', 'Globe': 'globe', 'Keyboard': 'keyboard', 'Flatten': 'layer_diagonal', 'Terminal': 'window_console',
    'EditText': 'edit', 'Crop': 'crop', 'Link': 'link', 'Play': 'play', 'Pause': 'pause', 'Speaker': 'read_aloud', 'CheckBox': 'checkbox_checked', 'TextBox': 'textbox', 'LongTextBox': 'textbox_align_top', 'Dropdown': 'textbox_more', 'Chapter': 'bookmark_add',
    'Bold': 'text_bold', 'SideLeft': 'text_align_left', 'SideMiddle': 'text_align_center', 'SideRight': 'text_align_right', 'Fill': 'paint_bucket',
}

data = open(sys.argv[1], 'rb').read()
fonts = []
for match in re.finditer(b'\x00\x01\x00\x00\x00[\x08-\x14]', data):
    try:
        font = TTFont(io.BytesIO(data[match.start():]))
        if len(font.getGlyphOrder()) > 1000 and any('fluent' in name for name in font.getGlyphOrder()[:50]):
            fonts.append(font)
    except Exception:
        pass
regular = next(font for font in fonts if any(name.endswith('_regular') for name in font.getGlyphOrder()))
names = set(regular.getGlyphOrder())
glyphs = regular.getGlyphSet()
units = regular['head'].unitsPerEm
lines, missing = [], []
for name, icon in ICONS.items():
    glyph = next((f'ic_fluent_{icon}_{size}_regular' for size in (20, 24, 16, 28) if f'ic_fluent_{icon}_{size}_regular' in names), None)
    if glyph is None:
        missing.append(icon)
        continue
    pen = SVGPathPen(glyphs, ntos=lambda value: ('%.2f' % value).rstrip('0').rstrip('.'))
    scale = 20 / units
    glyphs[glyph].draw(TransformPen(pen, (scale, 0, 0, -scale, 0, 20 + regular['hhea'].descent * scale)))
    lines.append(f'    public const string {name} = "{pen.getCommands()}";')
if missing:
    sys.exit('Not in the font: ' + ', '.join(missing) + '\n' + '\n'.join(sorted(n for n in names if any(n.startswith('ic_fluent_' + m.split('_')[0]) for m in missing))[:80]))
open(sys.argv[2], 'w', encoding='utf-8', newline='\n').write(
    'namespace OddPdfs.UI;\n\n/// <summary>Outlines in a box of 20 by 20, from Microsoft\'s Fluent System Icons (MIT). Made by scripts/make-icons.py.</summary>\ninternal static class Icons\n{\n' + '\n'.join(lines) + '\n}\n')
print(len(lines), 'icons')
