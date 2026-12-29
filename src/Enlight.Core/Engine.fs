namespace Enlight.Core

open System
open Enlight.Contracts

module Engine =
    let CanAdvance (current: int64) (expected: int64) =
        current = expected && current >= 0L && current < Int64.MaxValue

    let Rename (state: Course) (command: RenameCourse) =
        if CanAdvance state.Revision command.ExpectedRevision && not (String.IsNullOrWhiteSpace command.Title) then
            Course(state.Id, state.Revision + 1L, command.Title.Trim())
        else
            state

    let private commit (state: CourseContent) nodes =
        let header = Course(state.Header.Id, state.Header.Revision + 1L, state.Header.Title)
        let next = CourseContent(header, nodes, state.Assets, state.Assessment)
        if Tree.valid next then Decision(next, Rejection.None)
        else Decision(state, Rejection.InvalidTree)

    let Decide (state: CourseContent) (batch: EditBatch) =
        if state.Header.Id <> batch.ProjectId then Decision(state, Rejection.WrongProject)
        elif not (CanAdvance state.Header.Revision batch.ExpectedRevision) then Decision(state, Rejection.StaleRevision)
        elif batch.Changes.Length = 0 then Decision(state, Rejection.InvalidEdit)
        else
            let result = batch.Changes |> Array.fold (fun acc change ->
                acc |> Option.bind (fun nodes -> Tree.change nodes change)) (Some state.Nodes)
            match result with
            | None -> Decision(state, Rejection.InvalidEdit)
            | Some nodes -> commit state nodes

    let Undo (state: CourseContent) (before: CourseContent) (expected: int64) =
        if state.Header.Id <> before.Header.Id then Decision(state, Rejection.WrongProject)
        elif not (CanAdvance state.Header.Revision expected) then Decision(state, Rejection.StaleRevision)
        else commit state before.Nodes
