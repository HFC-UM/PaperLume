param([string]$ModelDir)
$ErrorActionPreference = 'Stop'
Set-Location (Split-Path -Parent $PSScriptRoot)
New-Item -ItemType Directory -Force build, build/lib, build/notices, build/models | Out-Null
Add-Type -AssemblyName System.IO.Compression.FileSystem
function Get-CheckedFile($file,$url,$hash,$source) {
    if (!(Test-Path -LiteralPath $file)) {
        if ($source) { Copy-Item -LiteralPath $source -Destination $file }
        else { Invoke-WebRequest -UseBasicParsing -Uri $url -OutFile $file }
    }
    if ((Get-FileHash -LiteralPath $file).Hash -ne $hash) { throw "Unexpected checksum for $file" }
}
function Get-PackageFiles($name,$version,$hash,$pattern,$alias) {
    if (!$alias) { $alias=$name }
    $file="build/$alias.zip"
    Get-CheckedFile $file "https://api.nuget.org/v3-flatcontainer/$name/$version/$name.$version.nupkg" $hash
    $zip=[IO.Compression.ZipFile]::OpenRead((Resolve-Path $file))
    try {
        foreach($item in $zip.Entries) {
            $out=$null
            if ($item.FullName -match $pattern) { $out="build/lib/"+$item.Name }
            elseif ($item.FullName -match '^(license|notice|thirdpartyNotices|third-party-notices)(\.txt)?$') { $out="build/notices/$name-"+$item.Name }
            if ($out) { [IO.Compression.ZipFileExtensions]::ExtractToFile($item,(Join-Path $PWD $out),$true) }
        }
    } finally { $zip.Dispose() }
}
Get-PackageFiles 'microsoft.web.webview2' '1.0.4443.33' 'A570CB0767DB31C525040C4F889AA32CEDBD71FF92D5FC2E0E98B85F9530D44B' '^(lib/net462/Microsoft.Web.WebView2.(Core|WinForms)|build/native/x64/WebView2Loader)\.dll$' 'webview'
Get-PackageFiles 'microsoft.ml.onnxruntime' '1.24.4' '4B978D5065B85E7004B6C6F60CA494BD978FBE6836CBF0A0B52D82B61AB99638' '^runtimes/win-x64/native/.*\.dll$' 'ort'
Get-PackageFiles 'microsoft.ml.onnxruntime.managed' '1.24.4' '95CC5D366E876BCC9C39E87AF277278AA3DF56108FB572C884BF21F6B9E22182' '^lib/netstandard2.0/.*\.dll$' 'managed'
Get-PackageFiles 'system.memory' '4.5.5' '10F43DA352A29FB2B3188E4EDD4DCF5100194C8B526E4F61FE2E2B5623775A22' '^lib/net461/.*\.dll$'
Get-PackageFiles 'system.buffers' '4.5.1' 'C30B3DD2C7E2F4CEE4B823D692FD42118309B42AB1F5007F923D329A5B0D6B12' '^lib/net461/.*\.dll$'
Get-PackageFiles 'system.numerics.vectors' '4.5.0' 'A9D49320581FDA1B4F4BE6212C68C01A22CDF228026099C20A8EABEFCF90F9CF' '^lib/net46/.*\.dll$'
Get-PackageFiles 'system.runtime.compilerservices.unsafe' '4.5.3' '96764C52A44EE1161151E48EF07489F72047A851CB55B99E9F01D6908536D1A9' '^lib/net461/.*\.dll$'
function Get-PaddleFile($name,$url,$hash) {
    $source=if ($ModelDir) { Join-Path $ModelDir $name }
    Get-CheckedFile "build/models/$name" $url $hash $source
}
Get-PaddleFile 'PP-OCRv6_small_det.onnx' 'https://huggingface.co/PaddlePaddle/PP-OCRv6_small_det_onnx/resolve/main/inference.onnx' 'D73E0058B7A8086BBD57F3D10B8BCD4FF95363F67E06E2762B5E814FE9C9410E'
Get-PaddleFile 'PP-OCRv6_small_rec.onnx' 'https://huggingface.co/PaddlePaddle/PP-OCRv6_small_rec_onnx/resolve/main/inference.onnx' '5435FD747C9E0EFE15A96D0B378D5BD157E9492ED8FD80EDF08F30D02FA24634'
Get-PaddleFile 'ppocrv6_dict.txt' 'https://raw.githubusercontent.com/PaddlePaddle/PaddleOCR/main/ppocr/utils/dict/ppocrv6_dict.txt' 'B5F2BFE2BDD9448429E3E82B51C789775D9B42F2403D082B00662EB77E401C5D'
