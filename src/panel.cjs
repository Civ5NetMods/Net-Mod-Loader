'use strict';
// Match the front-end ModsBrowser frame and its bottom navigation strip.
module.exports = function panel(rows,updates=false) {
  function text(id,x,y,limit,sz=18,anchor='L,T') {
    return `<Label ID="C5ML${id}" Anchor="${anchor}" Offset="${x},${y}" TruncateWidth="${limit}" Font="TwCenMT${sz}" ColorSet="Beige_Black_Alpha" FontStyle="Shadow" String=""/>`;
  }
  function button(id,x,y,width,label,anchor='L,T',caption='') {
    return `<GridButton Style="SmallButton" Anchor="${anchor}" Offset="${x},${y}" Size="${width},32" StateOffsetIncrement="0,0" ID="C5ML${id}"><Label Anchor="C,C" Offset="0,0" ID="C5ML${label}" Font="TwCenMT18" ColorSet="Beige_Black_Alpha" FontStyle="Shadow" String="${caption}"/></GridButton>`;
  }
  const height=updates?68:72, stateX=updates?290:406;
  const divider='<Image Anchor="C,B" Offset="0,0" Texture="HorizontalTrim.dds" Size="926,2"/>';
  const primary=(id,label)=>button(id,20,18,174,label,'R,T');
  const lines=[
    '<Container ID="C5MLOverlay" Anchor="C,C" Size="Full,Full" Hidden="1">',
    '<Box Style="BGBlock"/>',
    '<Grid ID="C5MLPanel" Size="960,650" Anchor="C,C" Offset="0,39" Padding="0,0" Style="Grid9DetailFive140" ConsumeMouse="1">',
    '<Label Style="MenuTitleCaption" ID="C5MLTitle" String="Multiplayer Mods - Civ5 Mod Loader"/>',
    '<Box Style="MenuLeftSideTreatment"/><Box Style="MenuRightSideTreatment"/>',
    '<Box Style="MenuTopTreatment"/><Box Style="MenuBottomTreatment"/>',
    '<Image Anchor="C,T" Offset="0,44" Texture="HorizontalTrim.dds" Size="926,2"/>',
    '<Box Anchor="C,T" Size="926,34" Offset="0,46" Color="0,0,0,128">',
    text('Heading',26,6,updates?250:340),text('Current',stateX,6,290),text('After',updates?356:348,6,158,18,'C,T'),
    '</Box>',
    '<Image Anchor="C,T" Offset="0,80" Texture="HorizontalTrim.dds" Size="926,2"/>'
  ];
  // Keep the loader independent of paginated modules and their enable switches.
  const row=(id,index)=>`<Box ID="C5ML${id}" Anchor="C,T" Offset="0,${84+index*height}" Size="926,${height}" Color="Black.0">`;
  if(updates)lines.push(
    row('LoaderRow',0),text('LoaderName',26,21,250,20),text('UpdateStatus',stateX,22,248),
    button('Changes',548,18,174,'ChangesLabel'),primary('Update','UpdateLabel'),
    divider,'</Box>');
  for (let i=1;i<=rows;i++) lines.push(
    row('Row'+i,updates?i:i-1),
    text('Name'+i,26,updates?21:23,updates?250:350,20),text('State'+i,stateX,updates?22:24,290),
    updates?primary('Toggle'+i,'Value'+i):button('Toggle'+i,40,20,150,'Value'+i,'R,T'),
    divider,'</Box>');
  lines.push(text('Footer',0,updates?504:484,888,18,'C,T'),
    '<Image Anchor="C,B" Offset="0,110" Texture="HorizontalTrim.dds" Size="926,5"/>',
    '<Box Anchor="C,B" AnchorSide="I.I" Offset="0,54" Size="910,56" Color="255,255,255,0">',
    button('Close',14,0,150,'CloseLabel','L,B','TXT_KEY_MODDING_BACK'),
    button('Prev',218,0,72,'PrevLabel','R,B','&lt;'),
    text('Page',303,5,92,18,'C,B'),button('Next',14,0,72,'NextLabel','R,B','&gt;'),
    '</Box>','</Grid>','</Container>');
  if(updates)lines.splice(-1,0,
    '<Container ID="C5MLNotes" Anchor="C,C" Size="Full,Full" Hidden="1">',
    '<Box Style="BGBlock" ConsumeMouse="1"/>',
    '<Grid Anchor="C,C" Size="780,490" Padding="0,0" Style="Grid9DetailFive140" ConsumeMouse="1">',
    text('NotesTitle',0,36,694,20,'C,T'),
    '<Label ID="C5MLNotesBody" Anchor="L,T" Offset="54,88" WrapWidth="670" Font="TwCenMT18" ColorSet="Beige_Black_Alpha" String=""/>',
    button('Dismiss',46,40,150,'DismissLabel','L,B'),
    button('Install',46,40,230,'InstallLabel','R,B'),'</Grid>','</Container>');
  return lines.join('\n');
};
