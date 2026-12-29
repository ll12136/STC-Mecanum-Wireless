#ifndef WHEELS_H
#define WHEELS_H
/* Proposed harness, not a measurement. P1.0..7 -> A1,A2,B1,B2,C1,C2,D1,D2.
 * Viewed from ABOVE, looking toward the front of the car:
 *             A (front left)     B (front right)
 *             C (rear left)      D (rear right)
 * Input 1 for each wheel is provisionally defined as forward. If a motor
 * is backwards, with power OFF swap its motor leads OR swap its F/R pair
 * below. The four pairs must remain disjoint. Do not swap supply leads. */
#define FL_F 0x01
#define FL_R 0x02
#define FR_F 0x04
#define FR_R 0x08
#define RL_F 0x10
#define RL_R 0x20
#define RR_F 0x40
#define RR_R 0x80
#if (FL_F | FL_R | FR_F | FR_R | RL_F | RL_R | RR_F | RR_R) != 0xFF
#error Wheel wiring must cover all eight P1 pins
#endif
#if (FL_F + FL_R + FR_F + FR_R + RL_F + RL_R + RR_F + RR_R) != 255
#error Motor direction bits overlap
#endif
#if ((FL_F | FL_R) != 3) || ((FR_F | FR_R) != 12) || ((RL_F | RL_R) != 48) || ((RR_F | RR_R) != 192)
#error Rewire motor terminals to A=FL B=FR C=RL D=RR before use
#endif
#endif
