<#
.SYNOPSIS
  Applies the GitHub-side protections for a public repository. Run once, right after it goes public.

.DESCRIPTION
  Several of these settings are refused while the repo is private on a free plan, hence "right after
  flipping the visibility". Idempotent apart from the ruleset (skipped when `protect-main` exists).
  Needs `gh` logged in.

    - every outside contributor's workflow needs the owner's approval
    - the default workflow token is read-only and Actions cannot approve pull requests
    - secret scanning with push protection, Dependabot alerts and security updates
    - ruleset `protect-main`: pull request required, no force-push, no deletion; the repository admin
      bypasses it so merging one's own PRs keeps working
#>
[CmdletBinding()]
param([string]$Repo = 'piotr6789/app-launcher')

$ErrorActionPreference = 'Stop'
$script:failed = $false

function Invoke-Gh([string[]]$ApiArgs, $Body) {
    $label = $ApiArgs -join ' '
    if ($null -ne $Body) {
        $out = ($Body | ConvertTo-Json -Depth 10) | gh api @ApiArgs --input - 2>&1
    } else {
        $out = gh api @ApiArgs 2>&1
    }
    if ($LASTEXITCODE -eq 0) {
        Write-Host "[ok  ] $label"
    } else {
        $script:failed = $true
        Write-Host "[FAIL] $label"
        Write-Host ('       ' + (($out | Out-String).Trim() -split "`n")[0])
    }
}

Invoke-Gh @('-X', 'PUT', "repos/$Repo/actions/permissions/fork-pr-contributor-approval") @{ approval_policy = 'all_external_contributors' }
Invoke-Gh @('-X', 'PUT', "repos/$Repo/actions/permissions/workflow") @{ default_workflow_permissions = 'read'; can_approve_pull_request_reviews = $false }
Invoke-Gh @('-X', 'PATCH', "repos/$Repo") @{ security_and_analysis = @{
    secret_scanning = @{ status = 'enabled' }
    secret_scanning_push_protection = @{ status = 'enabled' } } }
Invoke-Gh @('-X', 'PUT', "repos/$Repo/vulnerability-alerts") $null
Invoke-Gh @('-X', 'PUT', "repos/$Repo/automated-security-fixes") $null

$existing = gh api "repos/$Repo/rulesets" --jq '.[].name' 2>$null
if ($existing -contains 'protect-main') {
    Write-Host '[skip] ruleset protect-main already exists'
} else {
    Invoke-Gh @('-X', 'POST', "repos/$Repo/rulesets") @{
        name = 'protect-main'
        target = 'branch'
        enforcement = 'active'
        conditions = @{ ref_name = @{ include = @('~DEFAULT_BRANCH'); exclude = @() } }
        bypass_actors = @(@{ actor_id = 5; actor_type = 'RepositoryRole'; bypass_mode = 'always' })
        rules = @(
            @{ type = 'deletion' },
            @{ type = 'non_fast_forward' },
            @{ type = 'pull_request'; parameters = @{
                required_approving_review_count = 0
                dismiss_stale_reviews_on_push = $true
                require_code_owner_review = $false
                require_last_push_approval = $false
                required_review_thread_resolution = $false } })
    }
}

if ($script:failed) { Write-Host "`nSome steps failed: review the lines above."; exit 1 }
Write-Host "`nAll applied."
