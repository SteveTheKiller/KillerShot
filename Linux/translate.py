"""Translates KillerShot's WPF XAML into Linux/gen. Run it before every Linux build.
The translator itself is the family's, in Kit/wpf2ava.py; this file holds only what is KillerShot's."""
import os, re, sys
sys.dont_write_bytecode=True
sys.path.insert(0,os.path.join(os.path.dirname(os.path.abspath(__file__)),'Kit'))
import wpf2ava as w
w.configure(namespaces='xmlns:editor="using:KillerShot.Editor" xmlns:files="using:KillerShot.Files" xmlns:shellns="using:KillerShot.Files" '
    'xmlns:models="using:KillerShot.Files" xmlns:kc="using:KillerShot.Controls" xmlns:kui="using:KillerShot.Controls" xmlns:sys="using:System" '
    'xmlns:scenes="using:KillerShot.Scenes"',
    rows={'TabStrip':'files:FilesTab','ResultsList':'files:FileEntry'})
def controls_local(f):
    """The header says local: is KillerShot.Shell, as MainWindow and LibraryView mean it; in the files whose local: is
    KillerShot.Controls the prefix becomes controls: as each one is written."""
    def go():
        real=w.write
        def write(p,s):
            src=os.path.join(w.SRC,p[:-6]+'.xaml') if p.endswith('.axaml') else ''
            if src and 'xmlns:local="clr-namespace:KillerShot.Controls"' in open(src,encoding='utf-8').read():
                s=re.sub(r'(?<![\w:])local:','controls:',s)
            real(p,s)
        w.write=write
        try: f()
        finally: w.write=real
    return go
w.themes_and_languages()
def linux_wording():
    """A string with a ...Linux twin shows the twin's text here, so shared code and XAML keep asking for one key.
    A key with a ...Windows text too is a pair the code picks from (the tooltip of Killer icons), and the label stays."""
    folder=os.path.join(w.OUT,'Strings')
    for f in os.listdir(folder):
        p=os.path.join(folder,f); s=open(p,encoding='utf-8').read()
        twins={k:t for k,t in re.findall(r'x:Key="(\w+)Linux"[^>]*>([^<]*)<',s) if 'x:Key="%sWindows"'%k not in s}
        s=re.sub(r'(x:Key="(\w+)"[^>]*>)([^<]*)',lambda m:m[1]+twins.get(m[2],m[3]),s)
        with open(p,'w',encoding='utf-8',newline='\n') as out: out.write(s)
linux_wording()
# The styles KillerShot uses. The kit writes ScrollBar, ToolTip, Separator, the menus, the two scroll viewers and Slider by
# hand, so their WPF versions stay behind. The calendar styles serve only a Windows self-test.
CONTROLS={'AccentDot','BareButton','BoolToVis','BrandSansFont','Card','CardCaptionWidth','CardLabel','CardMenu','CardQuickButton','CardSegment',
 'CardSlot','CardToggle','CheckBox','ChromeButton','ChromeCloseButton','ColHeaderBtn','ComboBox','ComboBoxItem','DangerCloseButton','DangerRed',
 'DarkPasswordBox','PasswordBox','DarkTextBox','DetailsTemplate','DialogCard','DialogPickerTextBox','FlyoutCard','FlyoutGrain','FolderTreeItem','FolderTreeView','GrainTileBrush',
 'GrungeCalendarNavButton','IconTemplate','IsGlyphContent',
 'IsLastChild','KsToggle','LanguageRow','MenuIcon','OutlineButton','OverlayCloseButton','PanelIconGrid','PanelListCols','PanelMenuItem','PanelStack','PickerColBtn',
 'PickerMeta','PickerName','PickerPlaceRow','PickerRow','PickerRowContent','PickerViewBtn','PrimaryButton','RadioButton','RailButton','SmallGlyphButton','RowTemplate',
 'ScrollBottomCue','ScrollBottomCueBrush','ScrollCueBase','ScrollLeftCue','ScrollLeftCueBrush','ScrollRightCue','ScrollTopCue',
 'SurfaceButton','SurfaceToggle','TabCloseButton','TextBox','TextInputContextMenu','ThemeCheck','ThemeRadio','ThinSlider','TitleNameButton','ToolbarButton','TreeExpander',
 'TreeName','ViewToggleBtn','WordmarkAccentFont','WordmarkFont'}
def rewritten(*pairs):
    """Changes the text of a translated file as it is written; a pair that no longer matches stops the build."""
    real=w.write
    def write(p,s):
        if p.endswith('.axaml'):
            for a,b in pairs:
                if a not in s: raise SystemExit('translate: %s no longer has %s'%(p,a))
                s=s.replace(a,b); w.hand['rewritten']+=1
        real(p,s)
    return write
def but(f,*pairs):
    def go():
        real=w.write; w.write=rewritten(*pairs)
        try: f()
        finally: w.write=real
    return go
w.run('Controls.xaml',lambda:w.dictionary('Controls/Controls.xaml',CONTROLS,parts=('Slider',)))
def app_styles():
    """App.xaml's merged dictionaries are the theme, the controls, the Files styles and English; Program.cs loads each one itself."""
    load=w.load
    def loaded(p):
        e=load(p)
        for m in list(e.getElementsByTagName('ResourceDictionary.MergedDictionaries')): m.parentNode.removeChild(m)
        return e
    w.load=loaded
    try: w.dictionary('App.xaml',None,'AppStyles.axaml')
    finally: w.load=load
w.run('App.xaml',app_styles)
# Two gray words take the name's color while the row under the pointer is cut paper. The kit has no rule for a trigger with two
# bindings in a dictionary, so it is written here, before the selection's, which wins over it. The words carry both classes (WATCH).
GRAY_ON_HOVER=[(gray+(tag:='\n    <Setter Property="Tag" Value="{DynamicResource CutPaper}"/>'),
    gray+tag+'\n    <Style Selector="^.cut.over">\n      <Setter Property="Foreground" Value="{DynamicResource TextBrush}"/>\n    </Style>')
    for gray in('<Setter Property="Foreground" Value="{DynamicResource %sTextBrush}"/>'%k for k in('Muted','Dim'))]
# The translator needn't name those two, nor a tile's name, which has the color its rule would give it already.
w.KNOWN|={'MultiDataTrigger in %s: no rule for {Binding Tag, %s and {Binding IsMouseOver, RelativeSource={RelativeSource AncestorType=kui:FileStrip}}'%(style,w.SELF) for style in('ResultMuted','ResultDim')}
w.KNOWN.add('MultiDataTrigger in TileResultText: no rule for {Binding IsMouseOver, ElementName=TileBd} and {Binding IsSelected, RelativeSource={RelativeSource AncestorType=ListBoxItem}}')
w.run('FilesStyles.xaml',but(lambda:w.dictionary('Controls/FilesStyles.xaml'),*GRAY_ON_HOVER))
def main_window():
    load=w.load
    def named(p):
        e=load(p)
        # The ink is drawn by a Border here, so a grid that carries it gets one behind its content, as in Killendar.
        for g in list(e.getElementsByTagName('Grid')):
            if not g.getAttribute('icons:ThemeMotif.Part'): continue
            face=e.ownerDocument.createElement('Border'); face.setAttribute('IsHitTestVisible','False')
            for side in('Row','Column'): face.setAttribute('Grid.%sSpan'%side,'99')
            for k in('Background','icons:ThemeMotif.Part','icons:ThemeMotif.BaseBrush'):
                if g.hasAttribute(k): face.setAttribute(k,g.getAttribute(k)); g.removeAttribute(k)
            if face.hasAttribute('Background'): g.setAttribute('Background','Transparent')
            g.insertBefore(face,next(k for k in w.kids(g) if not k.tagName.startswith('Grid.'))); w.hand['ink behind a grid']+=1
        return e
    w.load=named
    # Avalonia gives the wordmark's two fonts a shorter line than WPF, which left "Killer" 3 above the file name's baseline.
    try: but(lambda:w.window('Shell/MainWindow'),('<TranslateTransform Y="-5"/>','<TranslateTransform Y="-2"/>'))()
    finally: w.load=load
w.run('MainWindow.xaml',main_window)
def page(p,ns,*pairs):
    """A WPF UserControl, under the compat layer's, with its events hooked when it loads."""
    def go(): w.write(p+'.axaml',w.control(w.begin(p))); w.hooks(p,ns,os.path.basename(p),True)
    (but(go,*pairs) if pairs else go)()
# The same for the dialogs' taller title bar, where "Killer" sat 4.7 higher than on Windows. DialogChrome.Wordmark, the color
# picker's, already lands where Windows has it and keeps its 5.
LEVEL=('<TranslateTransform Y="-5"/>','<TranslateTransform Y="-0.3"/>')
# The Files templates read the view's sizes through the list's Tag. A compiled binding has to be told what is in it, what
# the list of places holds, and that the collection page's content is the workspace's own property, not every UserControl's.
SIZES=('{Binding Tag.','{Binding ((files:ResultsViewState)Tag).')
PLACES=('x:Name="PlacesBox"','x:Name="PlacesBox" x:DataType="controls:PickerPlace"')
CONTENT=('RelativeSource={RelativeSource AncestorType=UserControl}}" x:CompileBindings="False"','RelativeSource={RelativeSource AncestorType=files:FilesWorkspace}}"')
# The words of a selected file take the selection's color. Their styles are in FilesStyles.xaml, so the words themselves say what to watch.
w.WATCH.update({style:w.WATCH['PickerMeta'] for style in('ResultText','ResultMuted','ResultDim','TileResultText')})
w.WATCH.update({style:{**w.WATCH[style],'Classes.cut':'{Binding Tag, RelativeSource={RelativeSource Self}}',
    'Classes.over':'{Binding IsPointerOver, RelativeSource={RelativeSource AncestorType=controls:FileStrip}}'} for style in('ResultMuted','ResultDim')})
# A column's grip shows while its column does. The view answers in WPF's Visibility, and IsVisible takes only true or false.
GRIPS=[('IsVisible="{Binding ViewState.%sGripVisibility,'%c,'IsVisible="{Binding %s,'%shown) for c,shown in(('Location','!ViewState.LocationHidden'),
    *((c,'ViewState.%sVisible'%c) for c in('Size','Modified','Type','Created')))]
w.run('pages',controls_local(lambda:[page(*a) for a in(('Files/FilesView','KillerShot.Files',SIZES,PLACES,*GRIPS),('Files/FilesWorkspace','KillerShot.Files',CONTENT),
    ('Shell/LibraryView','KillerShot.Shell'),('Controls/DialogTitleBar','KillerShot.Controls',LEVEL))]))
w.run('dialogs',controls_local(lambda:[w.dialog('Controls/'+d) for d in('AlbumsDialog','CustomizeToolbarDialog','PromptDialog')]))
# The Print Screen switch drives the Windows keyboard hook. Linux has its own button for the key in Capture settings.
w.run('app settings',controls_local(but(lambda:w.dialog('Controls/AppSettingsDialog'),('x:Name="PrintScreenKeyBox"','x:Name="PrintScreenKeyBox" IsVisible="False"'))))
# These four draw their own title bar.
w.run('dialogs with a wordmark',controls_local(but(lambda:[w.dialog('Controls/'+d) for d in('ConfirmDialog','FileDialog','RecordingStorageDialog',
    'RedactDialog')],LEVEL)))
w.report()
