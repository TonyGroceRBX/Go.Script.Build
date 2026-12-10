# Requires https://github.com/google/addlicense

Get-ChildItem -Recurse -Filter *.cs |
Where-Object {
    $_.FullName -notlike "*GoScriptBuild\addons\*"
} |
ForEach-Object {
    addlicense -c "GoScriptBuild" -l "MPL-2.0" $_.FullName
}