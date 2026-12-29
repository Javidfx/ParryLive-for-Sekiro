param([Parameter(Mandatory)][string]$Exe)
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
if ((Get-FileHash $Exe).Hash -ne 'B34E4746BB75BFA3DDC2E16D78F4B4482AAF32D6D4745D01C3FDDFCB0388E2E4'){throw 'Expected the original ParryLive.exe'}
$pe=[System.Reflection.PortableExecutable.PEReader]::new([IO.File]::OpenRead((Resolve-Path $Exe).Path))
try {
 $md=[System.Reflection.Metadata.PEReaderExtensions]::GetMetadataReader($pe)
 $block=$pe.GetSectionData($pe.PEHeaders.CorHeader.ResourcesDirectory.RelativeVirtualAddress)
 foreach($h in $md.ManifestResources){
  $r=$md.GetManifestResource($h)
  $name=$md.GetString($r.Name)
  if($name -cmatch '^[A-Za-z0-9]+\.fxr$'){
   $offset=[int]$r.Offset
   $size=[BitConverter]::ToInt32([byte[]]$block.GetContent($offset,4),0)
   [IO.File]::WriteAllBytes("$PSScriptRoot\work\$name",[byte[]]$block.GetContent(($offset+4),$size))
  }
 }
} finally {$pe.Dispose()}

