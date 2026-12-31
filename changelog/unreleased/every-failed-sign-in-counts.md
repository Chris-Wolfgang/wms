type: fix

Wrong passwords sent in parallel are all counted towards the lockout (they raced for one row and only one counted), and parallel sign-ins, role changes and session revocations for one user no longer answer `412`.
