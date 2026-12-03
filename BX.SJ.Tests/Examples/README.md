All the files here should be converted with these regexes:
* `s/(namespace)\s+SJ\.Tests\.Examples/\1 SJ.Examples/`
* `s/public\s+(static\s+void)\s+TMain/\1 Main/`

Use [this powershell tool](../../Tools/BuildPrimaryBranch.ps1) (_I'm scared of bash and this project is m$ already_ [/j]) to exactly do that.
