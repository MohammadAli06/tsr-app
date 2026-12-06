# Check 4: Patrol on iOS

What was run, on which stack, and what it showed. The plan is `plan.md`; this is its check 4.

## How it is run

```
TSR_STACK=n TSR_PATROL_PLATFORM=ios TSR_IOS_SIMULATOR=<name or UDID> tools/patrol-lane.sh run            # reviewer journeys
TSR_STACK=n TSR_PATROL_PLATFORM=ios TSR_IOS_SIMULATOR=<name or UDID> tools/patrol-lane.sh run-personas   # persona journeys
```

A lane is a synthetic stack; Patrol never runs on the dev stack. The simulator shares the machine's loopback, so the app is
given the lane's own ports and nothing is forwarded. Every simulator and the Android emulator use Patrol's ports 8081 and 8082,
so one run at a time on the machine. A run in which no test started (`Total: 0`, exit 0: the app crashed at launch) is reported
as a failure.

## Result (6 Dec 2026, iOS 27.2 simulator, lanes 5 and 6, the build of PR 215)

Without PR 215 (the UIScene life cycle) the app does not launch on iOS 27 and no journey runs.

| Set | Ran | Passed |
|---|---|---|
| Reviewer journeys | 20 | 15 |
| Persona journeys | 39 (the optional WhatsApp link journey is not run) | 31 |

The 13 that fail, by cause:

| Cause | Journeys | Next |
|---|---|---|
| The simulator has no airplane mode | `reviewer_conduction_offline` | Cannot pass on a simulator; needs a device or another way to cut the network |
| A Patrol action that iOS does not have (`UnimplementedError`), or the share sheet is not detected | `reviewer_teacher_screens`, `persona_coordinator_claim_link`, `persona_member_notification_open`, `persona_gents_admin` | The journeys need an iOS branch for these steps |
| The app has no notification permission on the simulator (`UNErrorDomain` 2003 from `zonedSchedule`), though the journey's permission step reports success | `reviewer_class_reminders` | The harness must grant notifications on iOS |
| The journey stops after opening a link | `guest_article_link`, `reviewer_article_link`, `persona_member_claim_link`, `persona_member_guide_link`, `persona_member_parent_invite` | Not traced. A join link and the article journey's first link do open their screens; `guest_article_link` failed the same way on iOS 26.3 without PR 215 |
| Cannot scroll to the City field | `persona_super_admin_manage_class` | Not traced |
| The journey is out of date on both platforms: it expects no "Delete all quiz data", and a super admin holds `quiz:reset:all` since PR 209 | `persona_super_admin_quiz_admin` | Corrected: it now expects the button; passes on Android (6 Dec 2026), not run again on iOS |

`reviewer_send_feedback` failed once with a 401 (the lane's sign-in emulator did not answer in time while the machine was busy) and
passed when run again.

## Not done

- Android's last full run is 3 Dec 2026 (reviewer 20 of 20, personas 39 of 39), before PR 209. On 6 Dec three journeys ran on Android with
  the changed runner and passed: `reviewer_class_roster`, `guest_join_link`, `persona_super_admin_quiz_admin`.
- The second half of the check, every journey against the loaded copy, is not started: the loaded copy holds real data, and
  the journeys write. It needs the owner's decision on which copy and which journeys.
- No real device.
