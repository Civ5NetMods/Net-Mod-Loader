'use strict';
// Match the front-end ModsBrowser frame and its bottom navigation strip.
module.exports = function panel(rows) {
  function text(id,x,y,limit,sz=18,anchor='L,T') {
    return `<Label ID="C5ML${id}" Anchor="${anchor}" Offset="${x},${y}" TruncateWidth="${limit}" Font="TwCenMT${sz}" ColorSet="Beige_Black_Alpha" FontStyle="Shadow" String=""/>`;
  }
  function button(id,x,y,width,label,anchor='L,T',caption='') {
    return `<GridButton Style="SmallButton" Anchor="${anchor}" Offset="${x},${y}" Size="${width},32" StateOffsetIncrement="0,0" ID="C5ML${id}"><Label Anchor="C,C" Offset="0,0" ID="C5ML${label}" Font="TwCenMT18" ColorSet="Beige_Black_Alpha" FontStyle="Shadow" String="${caption}"/></GridButton>`;
  }
  const height=68, stateX=290;
  const divider='<Image Anchor="C,B" Offset="0,0" Texture="HorizontalTrim.dds" Size="926,2"/>';
  const lines=[
    '<Container ID="C5MLOverlay" Anchor="C,C" Size="Full,Full" Hidden="1">',
    '<Box Style="BGBlock"/>',
    '<Grid ID="C5MLPanel" Size="960,650" Anchor="C,C" Offset="0,39" Padding="0,0" Style="Grid9DetailFive140" ConsumeMouse="1">',
    '<Label Style="MenuTitleCaption" ID="C5MLTitle" String="Multiplayer Mods - Net Mod Loader"/>',
    '<Box Style="MenuLeftSideTreatment"/><Box Style="MenuRightSideTreatment"/>',
    '<Box Style="MenuTopTreatment"/><Box Style="MenuBottomTreatment"/>',
    '<Image Anchor="C,T" Offset="0,44" Texture="HorizontalTrim.dds" Size="926,2"/>',
    '<Box Anchor="C,T" Size="926,34" Offset="0,46" Color="0,0,0,128">',
    text('Heading',26,6,250),text('Current',stateX,6,290),text('After',356,6,158,18,'C,T'),
    '</Box>',
    '<Image Anchor="C,T" Offset="0,80" Texture="HorizontalTrim.dds" Size="926,2"/>'
  ];
  // Keep the loader independent of paginated modules and their enable switches.
  const row=(id,index)=>`<Box ID="C5ML${id}" Anchor="C,T" Offset="0,${84+index*height}" Size="926,${height}" Color="Black.0">`;
  lines.push(
    row('LoaderRow',0),text('LoaderName',26,21,250,20),text('UpdateStatus',stateX,22,212),
    button('Changes',502,18,96,'ChangesLabel'),button('Update',604,18,196,'UpdateLabel'),
    button('RemoveLoader',806,18,100,'RemoveLoaderLabel'),
    divider,'</Box>');
  for (let i=1;i<=rows;i++) lines.push(
    row('Row'+i,i),
    text('Name'+i,26,21,250,20),text('State'+i,stateX,8,212),text('ModStatus'+i,stateX,32,212,16),
    button('ModNotes'+i,502,18,96,'ModNotesLabel'+i),
    button('ModUpdate'+i,604,18,124,'ModUpdateLabel'+i),
    button('Toggle'+i,734,18,66,'Value'+i),
    button('Remove'+i,806,18,100,'RemoveLabel'+i),
    divider,'</Box>');
  lines.push(text('Footer',0,504,888,18,'C,T'),
    '<Image Anchor="C,B" Offset="0,110" Texture="HorizontalTrim.dds" Size="926,5"/>',
    '<Box Anchor="C,B" AnchorSide="I.I" Offset="0,54" Size="910,56" Color="255,255,255,0">',
    button('Close',14,0,150,'CloseLabel','L,B','TXT_KEY_MODDING_BACK'),
    button('Prev',218,0,72,'PrevLabel','R,B','&lt;'),
    text('Page',303,5,92,18,'C,B'),button('Next',14,0,72,'NextLabel','R,B','&gt;'),
    '</Box>','</Grid>','</Container>');
  lines.splice(-1,0,
    '<Container ID="C5MLNotes" Anchor="C,C" Size="Full,Full" Hidden="1">',
    '<Box Style="BGBlock" ConsumeMouse="1"/>',
    '<Grid Anchor="C,C" Size="780,490" Padding="0,0" Style="Grid9DetailFive140" ConsumeMouse="1">',
    text('NotesTitle',0,36,694,20,'C,T'),
    '<Label ID="C5MLNotesBody" Anchor="L,T" Offset="54,88" WrapWidth="670" Font="TwCenMT18" ColorSet="Beige_Black_Alpha" String=""/>',
    button('Dismiss',46,40,150,'DismissLabel','L,B'),
    button('Install',46,40,230,'InstallLabel','R,B'),'</Grid>','</Container>');
  return lines.join('\n');
};
