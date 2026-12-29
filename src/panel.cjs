'use strict';
// Match the front-end ModsBrowser frame and its bottom navigation strip.
module.exports = function panel() {
  function text(id,x,y,limit,sz=18,anchor='L,T') {
    return `<Label ID="C5ML${id}" Anchor="${anchor}" Offset="${x},${y}" TruncateWidth="${limit}" Font="TwCenMT${sz}" ColorSet="Beige_Black_Alpha" FontStyle="Shadow" String=""/>`;
  }
  function button(id,x,y,width,label,anchor='L,T',caption='') {
    return `<GridButton Style="SmallButton" Anchor="${anchor}" Offset="${x},${y}" Size="${width},32" StateOffsetIncrement="0,0" ID="C5ML${id}"><Label Anchor="C,C" Offset="0,0" ID="C5ML${label}" Font="TwCenMT18" ColorSet="Beige_Black_Alpha" FontStyle="Shadow" String="${caption}"/></GridButton>`;
  }
  function toggle() {
    const face=(state,y)=>`<Image ID="C5ML${state}" Anchor="C,C" Size="56,32" Texture="C5MLToggle.dds" TextureOffset="4,${y}" ConsumeMouse="0"/>`;
    return `<Container Anchor="L,T" Offset="716,8" Size="66,54">
      <Button Anchor="C,T" Offset="0,0" Size="56,32" ID="C5MLToggle">${face('On',0)}${face('Off',32)}</Button>
      ${text('ToggleLabel',0,33,66,16,'C,T')}
    </Container>`;
  }
  const iconGap=21, iconSize=43;
  const stateX=318, nameX=iconGap*2+iconSize, nameWidth=stateX-nameX-12;
  const emblem=(id)=>`<Image ID="C5ML${id}" Anchor="L,C" Offset="${iconGap},0" Size="${iconSize},${iconSize}" Texture="C5MLPanel.dds" TextureOffset="${id==='Icon'?64:0},0" ConsumeMouse="0"/>`;
  const title=(prefix)=>`<Stack ID="C5ML${prefix}TitleStack" Anchor="L,C" Offset="${nameX},0" StackGrowth="Bottom" Padding="6">
    ${text(prefix+'Name',0,0,nameWidth,20)}
    ${text(prefix+'Version',0,0,nameWidth,16)}
  </Stack>`;
  const activate=`<GridButton Style="SmallButton" Anchor="R,B" Offset="14,0" Size="228,32" StateOffsetIncrement="0,0" ID="C5MLActivate">
    <Image Anchor="C,C" Size="228,32" Texture="C5MLPanel.dds" TextureOffset="0,192" Color="223,227,255,215" ConsumeMouse="0"/>
    <ShowOnMouseOver>
      <Box Anchor="C,C" Size="220,24" Color="255,243,185,112" ConsumeMouse="0"/>
    </ShowOnMouseOver>
    <Label Anchor="C,C" ID="C5MLActivateLabel" Font="TwCenMT18" Color="46,28,5,255" String="" ConsumeMouse="0"/>
  </GridButton>`;
  const divider='<Image Anchor="C,B" Texture="HorizontalTrim.dds" Size="904,2" ConsumeMouse="0"/>';
  const lines=[
    '<Instance Name="C5MLModuleRow">',
    '<Box ID="C5MLRow" Size="904,68" Color="Black.0">',
    emblem('Icon'),title(''),
    '<Box ID="C5MLCompat" Anchor="L,T" Offset="312,5" Size="268,26" Color="189,133,26,62" Hidden="1" ConsumeMouse="0"/>',
    text('State',stateX,8,258),text('ModStatus',stateX,32,258,16),
    button('ModNotes',662,18,96,'ModNotesLabel'),
    button('ModUpdate',586,18,124,'ModUpdateLabel'),
    toggle(),
    button('Remove',788,18,100,'RemoveLabel'),
    button('Restore',730,18,158,'RestoreLabel'),
    divider,
    '</Box>','</Instance>',
    '<Container ID="C5MLOverlay" Anchor="C,C" Size="Full,Full" Hidden="1">',
    '<Box Style="BGBlock"/>',
    '<Grid ID="C5MLPanel" Size="960,650" Anchor="C,C" Offset="0,39" Padding="0,0" Style="Grid9DetailFive140" ConsumeMouse="1">',
    '<Label Style="MenuTitleCaption" ID="C5MLTitle" String="Multiplayer Mods by Civ5NetMods"/>',
    '<Box Style="MenuLeftSideTreatment"/><Box Style="MenuRightSideTreatment"/>',
    '<Box Style="MenuTopTreatment"/><Box Style="MenuBottomTreatment"/>',
    '<Image Anchor="C,T" Offset="0,44" Texture="HorizontalTrim.dds" Size="926,2"/>',
    '<Box Anchor="C,T" Size="926,34" Offset="0,46" Color="0,0,0,128">',
    text('Heading',nameX,6,nameWidth),text('Current',stateX,6,258),text('After',586,6,302),
    '</Box>',
    '<Image Anchor="C,T" Offset="0,80" Texture="HorizontalTrim.dds" Size="926,2"/>'
  ];
  // The static first child scrolls with the module rows appended by Lua.
  lines.push(
    '<ScrollPanel ID="C5MLScroll" Anchor="L,T" Offset="17,84" Size="904,408" Vertical="1" AutoScrollBar="1">',
    '<ScrollBar Style="VertSlider" Length="372" Offset="0,18" Anchor="R,T" AnchorSide="O,I"/>',
    '<UpButton Style="ScrollBarUp" Offset="0,0" Anchor="R,T" AnchorSide="O,I"/>',
    '<DownButton Style="ScrollBarDown" Offset="0,0" Anchor="R,B" AnchorSide="O,I"/>',
    '<Stack ID="C5MLList" Anchor="L,T" StackGrowth="Bottom" Padding="0">',
    '<Box ID="C5MLLoaderRow" Size="904,68" Color="Black.0">',
    emblem('LoaderIcon'),title('Loader'),
    text('UpdateStatus',stateX,22,258),
    button('Update',586,18,196,'UpdateLabel'),
    button('RemoveLoader',788,18,100,'RemoveLoaderLabel'),
    button('RestoreLoader',730,18,158,'RestoreLoaderLabel'),
    divider,'</Box>','</Stack>','</ScrollPanel>',
    text('Footer',34,504,620,16),
    '<Image Anchor="C,B" Offset="0,110" Texture="HorizontalTrim.dds" Size="926,5"/>',
    '<Box Anchor="C,B" AnchorSide="I.I" Offset="0,54" Size="910,56" Color="255,255,255,0">',
    button('Close',14,0,124,'CloseLabel','L,B','TXT_KEY_MODDING_BACK'),
    button('Refresh',146,0,184,'RefreshLabel','L,B'),
    button('Undo',338,0,172,'UndoLabel','L,B'),
    button('Apply',14,0,378,'ApplyLabel','R,B'),
    activate,
    '</Box>','</Grid>','</Container>');
  lines.splice(-1,0,
    '<Container ID="C5MLNotes" Anchor="C,C" Size="Full,Full" Hidden="1">',
    '<Box Style="BGBlock" ConsumeMouse="1"/>',
    '<Grid Anchor="C,C" Size="780,490" Padding="0,0" Style="Grid9DetailFive140" ConsumeMouse="1">',
    text('NotesTitle',0,46,694,20,'C,T'),
    '<Label ID="C5MLNotesBody" Anchor="L,T" Offset="54,88" WrapWidth="670" Font="TwCenMT18" ColorSet="Beige_Black_Alpha" String=""/>',
    button('Dismiss',46,50,150,'DismissLabel','L,B'),
    button('Install',46,50,230,'InstallLabel','R,B'),'</Grid>','</Container>');
  lines.splice(-1,0,
    '<Container ID="C5MLChoice" Anchor="C,C" Size="Full,Full" Hidden="1">',
    '<Box Style="BGBlock" ConsumeMouse="1"/>',
    '<Grid Anchor="C,C" Size="756,392" Padding="0,0" Style="Grid9DetailFive140" ConsumeMouse="1">',
    text('ChoiceTitle',0,40,670,20,'C,T'),
    '<Label ID="C5MLChoiceBody" Anchor="L,T" Offset="54,86" WrapWidth="648" Font="TwCenMT18" ColorSet="Beige_Black_Alpha" String=""/>',
    button('Keep',48,92,320,'KeepLabel','L,B'),
    button('Switch',48,92,320,'SwitchLabel','R,B'),
    button('ChoiceCancel',0,46,190,'ChoiceCancelLabel','C,B'),'</Grid>','</Container>');
  return lines.join('\n');
};
