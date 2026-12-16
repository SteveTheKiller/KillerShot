"""Translates KillerShot's WPF XAML into Linux/gen. Run it before every Linux build.
The translator itself is the family's, in Kit/wpf2ava.py; this file holds only what is KillerShot's."""
import os, re, sys
sys.dont_write_bytecode=True
sys.path.insert(0,os.path.join(os.path.dirname(os.path.abspath(__file__)),'Kit'))
import wpf2ava as w
w.configure(namespaces='xmlns:editor="using:KillerShot.Editor" xmlns:files="using:KillerShot.Files" xmlns:shellns="using:KillerShot.Files" '
    'xmlns:models="using:KillerShot.Files" xmlns:kc="using:KillerShot.Controls" xmlns:kui="using:KillerShot.Controls" xmlns:sys="using:System"')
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
# The styles KillerShot uses. The kit writes ScrollBar, ToolTip, Separator, the menus, the two scroll viewers and Slider by
# hand, so their WPF versions stay behind. The calendar styles serve only a Windows self-test.
CONTROLS={'AccentDot','BareButton','BoolToVis','BrandSansFont','Card','CardCaptionWidth','CardLabel','CardMenu','CardQuickButton','CardSegment',
 'CardSlot','CardToggle','CheckBox','ChromeButton','ChromeCloseButton','ColHeaderBtn','ComboBox','ComboBoxItem','DangerRed','DarkDataGridCell',
 'DarkTextBox','DetailsTemplate','DialogCard','DialogPickerTextBox','FlyoutCard','FlyoutGrain','FolderTreeItem','FolderTreeView','GrainTileBrush',
 'GrungeCalendarNavButton','IconTemplate','IsGlyphContent',
 'IsLastChild','KsToggle','MenuIcon','OutlineButton','OverlayCloseButton','PanelIconGrid','PanelListCols','PanelMenuItem','PanelStack','PickerColBtn',
 'PickerMeta','PickerName','PickerPlaceRow','PickerRow','PickerRowContent','PickerViewBtn','PrimaryButton','RadioButton','RailButton','RowTemplate',
 'ScrollBottomCue','ScrollBottomCueBrush','ScrollCueBase','ScrollLeftCue','ScrollLeftCueBrush','ScrollRightCue','ScrollTopCue',
 'SurfaceButton','TextBox','TextInputContextMenu','ThemeCheck','ThemeRadio','TitleNameButton','ToolbarButton','TreeExpander',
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
# Avalonia's TreeViewItem is not a content control, so the folder tree's rows keep their own alignment.
w.run('Controls.xaml',but(lambda:w.dictionary('Controls/Controls.xaml',CONTROLS,parts=('Slider',)),
    ('    <Setter Property="HorizontalContentAlignment" Value="Left"/>\n    <Setter Property="VerticalContentAlignment" Value="Center"/>\n',''),
    ('x:Name="PART_Header" HorizontalAlignment="{TemplateBinding HorizontalContentAlignment}"','x:Name="PART_Header" HorizontalAlignment="Left"')))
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
w.run('FilesStyles.xaml',lambda:w.dictionary('Controls/FilesStyles.xaml'))
w.run('MainWindow.xaml',lambda:w.window('Shell/MainWindow'))
def page(p,ns):
    """A WPF UserControl, under the compat layer's, with its events hooked when it loads."""
    w.write(p+'.axaml',w.control(w.begin(p))); w.hooks(p,ns,os.path.basename(p),True)
w.run('pages',controls_local(lambda:[page(p,ns) for p,ns in(('Files/FilesView','KillerShot.Files'),('Files/FilesWorkspace','KillerShot.Files'),
    ('Shell/LibraryView','KillerShot.Shell'),('Controls/DialogTitleBar','KillerShot.Controls'))]))
w.run('dialogs',controls_local(lambda:[w.dialog('Controls/'+d) for d in('AlbumsDialog','AppSettingsDialog','ConfirmDialog','CustomizeToolbarDialog',
    'FileDialog','PromptDialog','RecordingStorageDialog','RedactDialog')]))
w.report()
